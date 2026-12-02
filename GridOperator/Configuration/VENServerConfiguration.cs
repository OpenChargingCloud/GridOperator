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

using org.GraphDefined.Vanaheimr.Hermod;

using cloud.charging.open.protocols.WWCP.Node.Logins;

#endregion

namespace cloud.charging.open.GridOperator.Configuration
{

    /// <summary>
    /// The "webSocketServer" section of the configuration file of a grid
    /// operator: the WebSocket server the local controllers on its grid - its
    /// VENs - connect to, to speak OpenADR there rather than over HTTPS, and
    /// whether they may connect over the SSH subsystems of OpenADR as well.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The section is a message server's of WWCP_Node, read by it as
    /// <c>MessageServerConfiguration</c> - "enabled", "address", "port",
    /// "clientAuthentication", "checkCertificateRevocation", "ssh": { "enabled" },
    /// and what a message server may say beside them. What is the grid
    /// operator's is its name, its port and its defaults, here.
    /// </para>
    /// <para>
    /// <b>Switched off unless somebody says otherwise</b>: it opens a port to a
    /// network, and the VTN over HTTPS does not need it.
    /// </para>
    /// </remarks>
    public static class VENServerConfiguration
    {

        /// <summary>
        /// The name of this section in the configuration file.
        /// </summary>
        public const String  SectionName   = "webSocketServer";

        /// <summary>
        /// The name of the switch of OpenADR over SSH within it: "ssh": { "enabled": true }.
        /// </summary>
        public const String  SSHFieldName  = "ssh";

        /// <summary>
        /// The TCP port a local controller connects to, unless another is given.
        /// </summary>
        /// <remarks>
        /// Beyond the ports the other OpenChargingCloud boxes use - a smartphone
        /// 2346, a vehicle 2347, a station 2348 to 2350, a CSMS 2351 and 2352, a
        /// gateway 2353 and 2354, an EMSP 2355 and 2359, a roaming hub 2356, an
        /// energy meter 2357, the web interface of this grid operator 2358, a
        /// PKI 2360, a time server 2361 and a name server 2362 - which are tried
        /// out on the same bench: the next one nobody has.
        /// </remarks>
        public static readonly IPPort                           DefaultTCPPort               = IPPort.Parse(2363);

        /// <summary>
        /// How a client may authenticate where nothing says otherwise: every way.
        /// </summary>
        public static readonly WebSocketClientAuthentication[]  DefaultClientAuthentication  = WebSocketClientAuthentications.All;

    }

}
