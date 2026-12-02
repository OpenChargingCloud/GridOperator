/*
 * Copyright (c) 2014-2026 GraphDefined GmbH <achim.friedland@graphdefined.com>
 * This file is part of GridOperator <https://github.com/OpenChargingCloud/GridOperator>
 *
 * Licensed under the Affero GPL license, Version 3.0 (the "License");
 * you may not use this file except in compliance with the License.
 * You may obtain a copy of the License at
 *
 *     http://www.gnu.org/licenses/agpl.html
 *
 * Unless required by applicable law or agreed to in writing, software
 * distributed under the License is distributed on an "AS IS" BASIS,
 * WITHOUT WARRANTIES OR CONDITIONS OF ANY KIND, either express or implied.
 * See the License for the specific language governing permissions and
 * limitations under the License.
 */

#region Usings

using System.Collections.Concurrent;

using Newtonsoft.Json.Linq;

using org.GraphDefined.Vanaheimr.Illias;
using org.GraphDefined.Vanaheimr.Hermod;
using org.GraphDefined.Vanaheimr.Hermod.HTTP;
using org.GraphDefined.Vanaheimr.Hermod.WebSocket;

using cloud.charging.open.protocols.WWCP.Node;
using cloud.charging.open.protocols.WWCP.Node.Logins;
using cloud.charging.open.protocols.WWCP.Node.OpenADR;
using cloud.charging.open.protocols.WWCP.Node.Serving;
using cloud.charging.open.protocols.WWCP.Node.Streams;
using cloud.charging.open.protocols.WWCP.Node.Connections;
using cloud.charging.open.protocols.WWCP.Node.Certificates;
using cloud.charging.open.protocols.WWCP.Node.Configuration;

using cloud.charging.open.GridOperator.OpenADR;
using cloud.charging.open.GridOperator.Configuration;

using ConnectionType = cloud.charging.open.protocols.WWCP.Node.Connections.ConnectionType;

#endregion

namespace cloud.charging.open.GridOperator
{

    /// <summary>
    /// The local controllers on this grid - its VENs - that connect over a
    /// WebSocket of OpenADR, on a port of its own, or over an SSH subsystem of
    /// OpenADR of the node's SSH server, rather than over HTTPS.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>The port and its door are the node's</b> (round 5 of
    /// Node-Connections-Concept.md): two stream servers of WWCP_Node, one per
    /// binding of OpenADR - the JSON messages on the port of their own, the
    /// REST API hosted on it -, each handed by the port the WebSockets of its
    /// subprotocol, and over SSH the sessions of its subsystem. Who signs in,
    /// with what, and over which transport; who is in, waited for, or let go
    /// of where its connection changed - all of that is the node's, as for a
    /// meter reader of an energy meter or a registration authority of a PKI.
    /// </para>
    /// <para>
    /// <b>What connects is written down as a connection</b> of the type "VEN",
    /// one the other end makes, in the store of connections beside the
    /// configuration file, naming the VEN it is taken as. Nothing that is not
    /// written down gets in, whatever it signs in with.
    /// </para>
    /// <para>
    /// <b>What it may do is what its VEN may do at the VTN</b>, decided by the
    /// VTN as over HTTPS: the limits meant for it, its own reports. In the REST
    /// binding the stream of the connection is HTTP/1.1 to a VTN of its own -
    /// the same code over the same store, on an HTTP server that listens
    /// nowhere and serves nothing else, so that the JSON API and the web
    /// interface of this grid operator are not reached through a tunnel. The
    /// VEN is the connection's - see <see cref="VENTunnelStream"/> -, and no
    /// token is asked for. Where the connection comes to name another VEN, what
    /// is in over it is let go of here: the node does not look at the VEN.
    /// </para>
    /// <para>
    /// <b>The JSON messages of OpenADR</b> - the binding of messages - go to the
    /// same VTN: each request is the request of the REST API it stands for, put
    /// to that VTN as over a tunnel - see GridOperator.VENMessages.cs.
    /// </para>
    /// </remarks>
    public partial class GridOperator
    {

        #region Data

        /// <summary>
        /// The listener of the WebSocket port of OpenADR, as the node's
        /// certificate store names it: what a local controller connecting to it
        /// is shown.
        /// </summary>
        public const String VENListener = "openadr";

        /// <summary>
        /// What OpenADR over SSH is called in what the SSH server says.
        /// </summary>
        public const String OpenADROverSSHLabel = "OpenADR";

        /// <summary>
        /// What the port is to the log, where it can not be had.
        /// </summary>
        public static readonly NodePort              VENServerPort  = new ("The WebSocket server of OpenADR");

        /// <summary>
        /// What the door of the WebSocket port calls the port and who comes to it.
        /// </summary>
        public static readonly WebSocketSignInWords  VENWords       = new () {
                                                                          Port         = "the WebSocket port of OpenADR",
                                                                          Who          = "A local controller",
                                                                          PinnedLogin  = "a local controller",
                                                                          Realm        = "OpenADR",
                                                                          Tags         = [ "openadr", "ven" ],
                                                                          InboundTags  = [ "openadr", "ven" ]
                                                                      };

        /// <summary>
        /// What the log tags of the VENs are.
        /// </summary>
        private static readonly String[]                      venLogTags          = [ "openadr", "ven" ];

        /// <summary>
        /// The stream server of the JSON messages of OpenADR: the port, its door
        /// and its TLS.
        /// </summary>
        private StreamServer?                                 venMessagesServer;

        /// <summary>
        /// The stream server of the REST API of OpenADR, hosted on the port of
        /// the messages.
        /// </summary>
        private StreamServer?                                 venRESTServer;

        /// <summary>
        /// The HTTP server of the tunnels: never listening, with nothing on it
        /// but the VTN.
        /// </summary>
        private HTTPServer?                                   tunnelServer;

        /// <summary>
        /// What a VEN came in as: its connection, and what of it let it in then -
        /// kept as it was, as the store changes a connection in place.
        /// </summary>
        private sealed record VENDoor(String          ConnectionId,
                                      OpenADRBinding  Binding,
                                      Boolean         OverSSH,
                                      String?         Name,
                                      String?         VEN)
        {

            public static VENDoor Of(ConnectionEntry Entry)

                => new (Entry.Id,
                        Entry.OpenADRBinding,
                        Entry.IsSSH,
                        Entry.InboundName,
                        Entry.VEN);

        }

        /// <summary>
        /// A tunnel in now: what it came in as, its login, and how it is let go of.
        /// </summary>
        private sealed record VENTunnel(VENDoor             Door,
                                        User_Id             Login,
                                        Func<String, Task>  LetGo);

        /// <summary>
        /// The tunnels in now.
        /// </summary>
        private readonly ConcurrentDictionary<Object, VENTunnel>  venTunnels  = new (ReferenceEqualityComparer.Instance);

        private readonly CancellationTokenSource              vensStopping        = new ();

        #endregion

        #region Properties

        /// <summary>
        /// The stream server of the JSON messages of OpenADR, whose port the
        /// local controllers connect to.
        /// </summary>
        public StreamServer            VENMessagesServer
            => venMessagesServer ?? throw new InvalidOperationException("The servers of OpenADR are not built yet.");

        /// <summary>
        /// The stream server of the REST API of OpenADR, on the port of the messages.
        /// </summary>
        public StreamServer            VENRESTServer
            => venRESTServer     ?? throw new InvalidOperationException("The servers of OpenADR are not built yet.");

        /// <summary>
        /// Which local controllers may sign in over a WebSocket or over SSH, and with what.
        /// </summary>
        public WebSocketLogins         WebSocketLogins
            => VENMessagesServer.Logins;

        /// <summary>
        /// Which chains the certificate of a local controller connecting over the
        /// WebSocket port of OpenADR may lead to.
        /// </summary>
        public ClientTrustStore        ClientTrust
            => VENMessagesServer.ClientTrust;

        /// <summary>
        /// Who comes in at the WebSocket port of OpenADR: the sign-in checks of its door.
        /// </summary>
        public WebSocketSignIns        VENSignIns
            => VENMessagesServer.SignIns;

        /// <summary>
        /// What the WebSocket port of OpenADR presents, out of the node's store:
        /// the listener "openadr".
        /// </summary>
        public ListenerCertificate     VENServerCertificate
            => VENMessagesServer.ServerCertificate;

        /// <summary>
        /// The VTN of the tunnels of the REST API: the VTN over HTTPS, once more,
        /// on an HTTP server of its own that listens nowhere.
        /// </summary>
        public OpenADRVTNAPI           TunnelVTN               { get; private set; } = default!;

        /// <summary>
        /// What the WebSocket server of OpenADR is configured as, with every
        /// field filled in: the "webSocketServer" section.
        /// </summary>
        public MessageServerConfiguration  VENServerSettings
            => VENMessagesServer.Settings;

        /// <summary>
        /// The WebSocket server of OpenADR, the one that listens.
        /// </summary>
        public StreamWebSocketServer   VENServer
            => VENMessagesServer.Server;

        /// <summary>
        /// Whether the WebSocket server of OpenADR is listening right now.
        /// </summary>
        public Boolean                 VENServerRunning
            => venMessagesServer?.Running == true;

        /// <summary>
        /// Whether the WebSocket port of OpenADR speaks TLS, as decided when it started.
        /// </summary>
        public Boolean                 VENServerTLS
            => venMessagesServer?.TLS == true;

        /// <summary>
        /// Whether OpenADR is served over SSH right now.
        /// </summary>
        public Boolean                 OpenADROverSSHServed
            => venMessagesServer?.OverSSHServed == true;

        /// <summary>
        /// The logins in over a WebSocket or over SSH now, in either binding.
        /// </summary>
        public IReadOnlyList<String>   VENLoginsIn
            => [.. (venMessagesServer?.LoginsIn ?? []).
                       Concat  (venRESTServer?.LoginsIn ?? []).
                       Distinct(StringComparer.Ordinal).
                       Order   (StringComparer.Ordinal)];

        #endregion


        #region (private) BuildVENServer()

        /// <summary>
        /// The connections of the VENs, the two stream servers of OpenADR on one
        /// port, and the VTN of the tunnels. Nothing listens yet: the node
        /// starts the servers once its web interface listens.
        /// </summary>
        private void BuildVENServer()
        {

            #region The connections: VENs that connect, over OpenADR only

            // A VEN, and nothing else: it connects, and this grid operator
            // connects to nothing.
            UseConnections(
                new ConnectionRules {
                    Types                  = [ ConnectionType.VEN ],
                    Outbound               = false,
                    OCPP1_6                = false,
                    NamesTheNodeItLeadsTo  = false
                },
                $"gridoperator@{Environment.MachineName}",
                "openadr"
            );

            Connections.OnConnectionsChanged += LetGoOfWhatIsNoLongerLetIn;

            #endregion

            #region The port: the JSON messages, and the REST API hosted on it

            var setup = new MessageServerSetup(
                            Configuration:        ReadTheVENServer(),
                            DefaultTCPPort:       VENServerConfiguration.DefaultTCPPort,
                            Listener:             VENListener,
                            LoginNoun:            "local controller",
                            Words:                VENWords,
                            LogTags:              venLogTags,
                            SectionName:          VENServerConfiguration.SectionName,
                            SubDirectory:         null,
                            DefaultSubprotocols:  [ OpenADRWireNames.Subprotocol ],
                            Port:                 VENServerPort
                        );

            venMessagesServer = AddStreamServer(
                                    new StreamServerProtocol(
                                        Name:           "OpenADR",
                                        Version:        ProtocolVersion.OpenADR(OpenADRBinding.Messages),
                                        Subprotocols:   [ OpenADRWireNames.Subprotocol ],
                                        SshSubsystem:   OpenADRWireNames.SshSubsystem,
                                        Serve:          null,
                                        ServeMessages:  ServeMessagesOverWebSocket,
                                        ServeOverSSH:   ServeMessagesOverSSH
                                    ),
                                    setup
                                );

            venRESTServer     = HostStreamServer(
                                    venMessagesServer,
                                    new StreamServerProtocol(
                                        Name:           "OpenADR REST",
                                        Version:        ProtocolVersion.OpenADR(OpenADRBinding.REST),
                                        Subprotocols:   [ OpenADRWireNames.RestSubprotocol ],
                                        SshSubsystem:   OpenADRWireNames.RestSshSubsystem,
                                        Serve:          ServeTunnel
                                    ),
                                    setup with {
                                        Configuration        = null,
                                        DefaultSubprotocols  = [ OpenADRWireNames.RestSubprotocol ]
                                    }
                                );

            BuildVENMessages();

            #endregion

            #region The VTN of the tunnels

            // An HTTP server that is never started: it parses what comes through
            // a tunnel, and has nothing on it but the VTN - so that a request
            // through a tunnel reaches the VTN, and neither the JSON API nor the
            // web interface. A request waits as long as a tunnel is open: a VEN
            // asks every half a minute, and its connection is not dropped for
            // having said nothing in between.
            tunnelServer  = new HTTPServer(
                                HTTPServerName:           $"OpenChargingCloud {Kind.Product} v{Version}",
                                Description:              I18NString.Create("The VTN of the tunnels of OpenADR"),
                                DisableMaintenanceTasks:  true,
                                DisableWardenTasks:       true,
                                AutoStart:                false,
                                HeaderReadTimeout:        TimeSpan.FromDays(1)
                            );

            TunnelVTN     = new OpenADRVTNAPI(
                                tunnelServer,
                                this,
                                HTTPPath.Parse(OpenADRWireNames.RestTunnelPath.TrimEnd('/'))
                            );

            #endregion

        }

        #endregion

        #region (private) ReadTheVENServer()

        /// <summary>
        /// The "webSocketServer" section of the configuration file, as it is when
        /// the grid operator starts.
        /// </summary>
        /// <exception cref="InvalidOperationException">When the section says something this grid operator cannot do.</exception>
        private MessageServerConfiguration? ReadTheVENServer()
        {

            if (!ConfigFile.TryLoadDocument(out var document, out _) ||
                document[VENServerConfiguration.SectionName] is not JToken section ||
                section.Type == JTokenType.Null)
                return null;

            if (section is not JObject json)
                throw new InvalidOperationException($"'{ConfigFile.Path}': '{VENServerConfiguration.SectionName}' must be an object: the WebSocket server of OpenADR.");

            if (!MessageServerConfiguration.TryParse(json,
                                                     VENServerConfiguration.SectionName,
                                                     out var configuration,
                                                     out var error,
                                                     [ OpenADRWireNames.Subprotocol ],
                                                     NodeNoun))
                throw new InvalidOperationException($"'{ConfigFile.Path}': {error}");

            return configuration;

        }

        #endregion

        #region (private) StopVENs()

        /// <summary>
        /// Let go of whatever is served to the local controllers, before the node
        /// stops its servers.
        /// </summary>
        private Task StopVENs()

            => vensStopping.CancelAsync();

        #endregion


        #region (private) ServeTunnel(Connection, CancellationToken)

        /// <summary>
        /// One connection of the REST API of OpenADR - over a WebSocket or over
        /// SSH, let in by the node as the connection it came under: the stream
        /// of HTTP/1.1 to the VTN of the tunnels, as the VEN that connection
        /// names, until it ends or is let go of.
        /// </summary>
        private async Task ServeTunnel(StreamConnection   Connection,
                                       CancellationToken  CancellationToken)
        {

            var entry   = Connection.Connection;
            var ven     = entry.VEN ?? "";
            var remote  = IPSocket.TryParse(Connection.Peer) ?? IPSocket.Zero;
            var tunnel  = new VENTunnelStream(Connection.Stream, ven, entry.Id, Connection.Login.ToString(), Connection.Transport);
            var key     = new Object();

            using var letGo = CancellationTokenSource.CreateLinkedTokenSource(CancellationToken, vensStopping.Token);

            venTunnels[key] = new VENTunnel(
                                  VENDoor.Of(entry),
                                  Connection.Login,
                                  async because => {
                                      try { letGo.Cancel(); } catch (ObjectDisposedException) { }
                                      try { await tunnel.DisposeAsync(); } catch { }
                                  }
                              );

            VENCameIn(entry, Connection.Login, Connection.Peer, Connection.Transport, "speaking the REST API of OpenADR in a tunnel");

            try
            {

                // One connection of HTTP/1.1, kept alive as long as the tunnel
                // is open. What the HTTP server ends - a connection it closes
                // after its answer, a request it could not read - is the end of
                // the tunnel, as of a TCP connection: the VEN connects again.
                await tunnelServer!.HandleHTTPStreamAsync(
                          tunnel,
                          IPSocket.Zero,
                          remote,
                          CancellationToken: letGo.Token
                      );

            }
            catch (OperationCanceledException) when (letGo.IsCancellationRequested)
            { }
            finally
            {

                venTunnels.TryRemove(key, out _);

                try { await tunnel.DisposeAsync(); } catch { }

                VENWentOut(Connection.Login, Connection.Transport);

            }

        }

        #endregion

        #region (private) VENCameIn(Entry, Login, Peer, Transport, Speaking) / VENWentOut(Login, Transport)

        /// <summary>
        /// What came in as the given connection is in: said, with the VEN it is
        /// taken as. That it is connected the node writes down.
        /// </summary>
        private void VENCameIn(ConnectionEntry  Entry,
                               User_Id          Login,
                               String           Peer,
                               String           Transport,
                               String           Speaking)
        {

            var ven = Entry.VEN ?? "";

            Log.Info($"'{Login}' connected from {Peer} over {Transport}, as the VEN '{ven}', {Speaking}" +
                     (OpenADR.Login(ven) is null ? $" - which is no local controller of this {NodeNoun}, so every request is refused." : "."),
                     "openadr", "ven", "connections");

        }

        /// <summary>
        /// What came in went.
        /// </summary>
        private void VENWentOut(User_Id  Login,
                                String   Transport)
        {
            Log.Info($"'{Login}' is no longer connected over {Transport}.", "openadr", "ven", "connections");
        }

        #endregion

        #region (private) LetGoOfWhatIsNoLongerLetIn() / WhyNoLongerLetIn(Door)

        /// <summary>
        /// Let go of every VEN in now whose connection names another VEN than
        /// the one it came in as - the node lets go of what is removed, switched
        /// off, or written down for another binding, transport or name, and does
        /// not look at the VEN. It connects again, and is let in as its
        /// connection says then.
        /// </summary>
        private void LetGoOfWhatIsNoLongerLetIn()
        {

            if (Connections is null)
                return;

            foreach (var (key, tunnel) in venTunnels.ToArray())
                if (WhyNoLongerLetIn(tunnel.Door) is String why && venTunnels.TryRemove(key, out _))
                {
                    Log.Info($"'{tunnel.Login}' is let go of: {why}.", "openadr", "ven", "connections");
                    _ = tunnel.LetGo($"Let go of: {why}.");
                }

            LetGoOfMessagesNoLongerLetIn();

        }

        /// <summary>
        /// Why what came in as the given door is no longer let in here - or null,
        /// where its connection still names the VEN it came in as, or where it
        /// is the node's to let go of.
        /// </summary>
        private String? WhyNoLongerLetIn(VENDoor Door)

            => Connections?.Connections.FirstOrDefault(entry => entry.Id == Door.ConnectionId) is ConnectionEntry now &&
               now.VEN != Door.VEN
                   ? $"its connection is the VEN '{now.VEN}' now"
                   : null;

        #endregion

    }

}
