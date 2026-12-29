# Working on GridOperator

GridOperator is a grid operator (DSO) as a node of the OpenChargingCloud, in C#
on .NET 11 with a web interface in TypeScript: it keeps its grid connection
points in WWCP POI 3, publishes them to a roaming network, and sends limits to
local controllers as an OpenADR 3 VTN. It is a library; the program that runs it
is [GridOperatorCLI](https://github.com/OpenChargingCloud/GridOperatorCLI). Use
English for code, comments, documentation and commit messages.

## Find the right file

[README.md](README.md) has the table of the folders. Beside it:

| Area | Where |
| --- | --- |
| Sending and cancelling limits, reports, the local controllers | `GridOperator/GridOperator.OpenADR.cs` |
| The VTN over HTTP: tokens, events, reports, subscriptions | `GridOperator/OpenADR/OpenADRVTNAPI.cs` |
| What the VTN keeps, and what a restart forgets | `GridOperator/OpenADR/OpenADRStore.cs` |
| VENs that connect over WebSocket or SSH: their connections, the binding of messages, the REST tunnel | `GridOperator/GridOperator.VENConnecting.cs`, `GridOperator.VENMessages.cs`, `OpenADR/VENTunnelStream.cs` |
| The URLs a local controller is told | `GridOperator/GridOperator.PublicURLs.cs` |
| The sections of the configuration file only a grid operator has | `GridOperator/Configuration/` |
| A page of the web interface, its test beside it | `GridOperator/Frontend/src/pages/` |

What this repository only uses belongs elsewhere. Fix a defect there, and do not
work around it here:

| What | Repository |
| --- | --- |
| Sign-in, connections, SSH, certificates, the shared commands and web components (`@node/...`) | [WWCP_Node](https://github.com/OpenChargingCloud/WWCP_Node) |
| Change sets, the grid operator and its points as data | [WWCP_POI](https://github.com/OpenChargingCloud/WWCP_POI) |
| Events, reports and VENs of OpenADR 3 as data | [WWCP_OpenADR](https://github.com/OpenChargingCloud/WWCP_OpenADR) |
| HTTP, WebSocket, SSH, DNS | [Hermod](https://github.com/Vanaheimr/Hermod) |

A change in WWCP_Node reaches every other kind of node: keep it general there.

## Build and test

You need the .NET 11 SDK and Node.js 22 or newer. The projects reference their
siblings by relative path (`..\..\WWCP_Node\...`), so this repository builds only
beside them. The easy way is a recursive clone of GridOperatorCLI, where it is
`libs/GridOperator`. From this directory there:

```sh
dotnet build GridOperatorTests/GridOperatorTests.csproj --configuration Release
dotnet test GridOperatorTests/GridOperatorTests.csproj --configuration Release --no-build
npm --prefix GridOperator/Frontend run typecheck
npm --prefix GridOperator/Frontend run typecheck:test
npm --prefix GridOperator/Frontend test
```

- The build runs `npm ci` and webpack when their inputs changed, WWCP_Node's
  shared sources included, and embeds `Frontend/dist/`.
  `-p:SkipFrontendBuild=true` builds the backend alone, with what is in `dist/`.
- Run one test class with `--filter "FullyQualifiedName~VENTunnelTests"`.
- The build does not check the types of the frontend's tests: run
  `typecheck:test` as well.
- There is no CI in this repository. GridOperatorCLI runs these tests, so a
  change here is tested by whoever makes it.

## Rules to keep

- **One implementation, three ways to ask.** The web interface, the JSON API and
  the command line call the same methods of `GridOperator`. A command or a route
  never does the work itself.
- **A command is a new file** in `GridOperator/CommandLine/` and nothing else: it
  is found by its type. It belongs here and not into the program, because SSH and
  the tests use it too.
- **Every route asks for a permission**, on the resource `poi` or `openadr`
  (`GridOperatorAccess.cs`). The planner keeps the points and sends no limit; the
  dispatcher sends limits and changes no point. Test a new route with a role that
  may not use it.
- **A lost key is not made again.** The identification and the keys of the grid
  operator are made at the first start only. When a private key is missing, it
  does not start: a roaming network would not know the new one.
- **A secret is said once.** Only the hash of a client secret is kept. Secrets,
  tokens and private keys go into no log and no later answer.
- **Sign only what is ours.** `PublicationPlan` changes the grid operator's own
  properties and the points it maintains, and leaves points of others untouched.
- **A VEN sees only what is meant for it**: the events whose targets meet its
  own, its own reports and subscriptions, and itself.
- **Files are written whole**, beside the old one and then in its place, and a
  change counts only once its file is written.
- **Limits are kW in OpenADR, powers are W in POI 3.** Convert where the two meet.
- Say how many there are with `Wording.Counted`, not with "(s)".

## Write tests

- Add a test that fails without the change, and see it fail.
- Derive from `AGridOperatorTests`: a directory of its own for every test, clients
  signed in with a role (`SignedInAs`), and `Restarted()` for what has to outlive
  a restart.
- Take ports from `TestPorts` of `WWCP_Node_TestKit`, never a fixed one.
- Wait for a condition with a deadline, not for a fixed time. The node tells of a
  changed connection on a thread of its own, after its lock.
- `GridOperatorConformance` asks what every node has to answer. When it fails,
  the grid operator is wrong, or WWCP_Node changed the rule for all.
- A page test imports `test/gridOperator.ts` first, before the page: lit-html
  looks for the document while it is loaded.

## Style

Follow the file you are in. C#: the AGPL header, `#region` blocks, framework type
names (`String`, `Boolean`), parameters in PascalCase, aligned columns, XML
documentation on members, Newtonsoft for JSON. A comment says why, not what.

TypeScript stays at 6.0.x, as in every node of the family. Git
checks files out with CRLF on Windows; keep the line endings a file has.

## Prepare the change

- Update [README.md](README.md) when a route, a command or a section of the
  configuration changes, and the table in the remarks of `GridOperatorHTTPAPI.cs`
  or `OpenADRVTNAPI.cs` with a route.
- The subject of a commit is a sentence that says what is true now. Commits are
  signed; never bypass that. Never force-push.
- Push to every configured remote. Then GridOperatorCLI can advance its submodule.
- State which checks you ran and which you left out.
