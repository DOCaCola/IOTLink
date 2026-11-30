# Changelog
All notable changes to this project will be documented in this file.

The format is based on [Keep a Changelog](https://keepachangelog.com/en/1.0.0/),
and this project adheres to [Semantic Versioning](https://semver.org/spec/v2.0.0.html).

## [Unreleased]

## [3.1.0](https://github.com/DOCaCola/IOTLink/releases/tag/v3.1.0) - 2026-11-30

- Added **IOT Link Settings**, a Start menu app for editing engine and add-on settings. It offers forms with validation, a YAML editor, add-on switches, service start, stop and restart, an MQTT connection test, and live MQTT and agent status from the service. Saving keeps comments and formatting and leaves the previous version as a `.bak` file.
- Add-ons can ship a `config.schema.json` next to `config.yaml` to get a settings form. WindowsMonitor and ProcessMonitor include one. ProcessMonitor monitors can be added from the bundled templates, and process names can be picked from running processes.
- Changing a file included with `!include`, such as a ProcessMonitor template, now reloads the configuration.
- Secure MQTT WebSocket connections now use the `websocket` TLS settings. They previously used the `tcp` TLS settings.
- The ProcessMonitor templates no longer list the `grouped` option, which the add-on does not read.

## [3.0.0](https://github.com/DOCaCola/IOTLink/releases/tag/v3.0.0) - 2026-11-27

- **Breaking MQTT change.** Display, memory, network, disk, and power/battery readings now use retained JSON snapshots. Under the machine prefix, subscribe to `windows-monitor/stats/display/state`, `windows-monitor/stats/memory/state`, `windows-monitor/stats/network/state`, `windows-monitor/stats/hard-drive/state`, or `windows-monitor/stats/power/state`. Update direct subscribers and automations that use the retired per-value topics. Home Assistant discovery points the existing entities at the new snapshots.
- Each enabled ProcessMonitor publishes `process-monitor/processes/<monitor>/state` with `state` and `details`. Read `state` for `ON` or `OFF`. A stopped process or a filter mismatch has `details: null`. The separate `/sensor` topic is retired.
- Display updates respond to Windows display and HDR changes. Network readings are keyed by adapter ID and disks by drive letter. Disk space available to the current account is distinct from total free space. Unavailable battery estimates are JSON `null`.
- Screenshots default to disabled on new installations. Upgrades preserve existing configuration. The installer donation button has been removed.
- Fixed add-on version checks across major and minor version boundaries so existing compatible manifests load on 3.0.

## [2.4.1](https://github.com/DOCaCola/IOTLink/releases/tag/v2.4.1) - 2026-11-27

- Lowered the Windows target and x64 installer minimum to build 17763 so Windows 10 Enterprise LTSC 2019 (version 1809) passes the installer's version check.

## [2.4.0](https://github.com/DOCaCola/IOTLink/releases/tag/v2.4.0) - 2026-11-27

- The Windows service, agent, API, and bundled add-ons now run on .NET 11. The x64 installer includes the runtime and targets Windows 10 build 19041 or later.
- The installer upgrades an existing service in place and preserves installed add-on manifests and ProcessMonitor application definitions.
- The agent uses the built-in .NET WebSocket client. WindowsMonitor uses the matching display adapter name when Windows leaves the monitor name blank.

## [2.3.1](https://github.com/DOCaCola/IOTLink/releases/tag/v2.3.1) - 2026-11-27

- Updated Newtonsoft.Json to 13.0.4 across the service, agent, API, and bundled add-ons to address [CVE-2024-21907](https://github.com/advisories/GHSA-5crp-9r3c-p9vr).

## [2.3.0](https://github.com/DOCaCola/IOTLink/releases/tag/v2.3.0) - 2026-11-27

- WindowsMonitor publishes per-display desktop and active signal dimensions, refresh rate, monitor name, active HDR state, primary display flag, connector type, and rotation over MQTT with Home Assistant discovery.
- The agent caches display information and refreshes it when Windows reports a change. WindowsMonitor reduces repeated CPU, network, disk, uptime, and user queries. MQTT topic formatting and discovery metadata are cached.
- MQTT clients stop their reconnect workers on shutdown. Disabled monitors release their resources, inactive process entries expire, and configuration reloads reuse identical agent add-on assemblies.
- Fragmented screenshots use less temporary memory. The service reuses per-session agent handles and skips caller lookup for suppressed log messages.

## [Example - Keep at bottom of this file]
### Added
- Added CHANGELOG file. [@alexslx](https://gitlab.com/alexslx).
- Second important change. [@alexslx](https://gitlab.com/alexslx).

### Changed
- Changed something. [@alexslx](https://gitlab.com/alexslx).
- Important fix with reference. Fix #2. [@alexslx](https://gitlab.com/alexslx).

### Removed
- Something was removed. [@alexslx](https://gitlab.com/alexslx).
