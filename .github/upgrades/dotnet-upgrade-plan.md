# .NET 10.0 Upgrade Plan

## Execution Steps

Execute steps below sequentially one by one in the order they are listed.

1. Validate that a .NET 10.0 SDK required for this upgrade is installed on the machine and if not, help to get it installed.
2. Ensure that the SDK version specified in global.json files is compatible with the .NET 10.0 upgrade.
3. Upgrade SysBot.Base\SysBot.Base.csproj
4. Upgrade SysBot.Pokemon\SysBot.Pokemon.csproj
5. Upgrade SysBot.Pokemon.Discord\SysBot.Pokemon.Discord.csproj
6. Upgrade SysBot.Pokemon.ConsoleApp\SysBot.Pokemon.ConsoleApp.csproj
7. Upgrade SysBot.Pokemon.WinForms\SysBot.Pokemon.WinForms.csproj

## Settings

This section contains settings and data used by execution steps.

### Excluded projects

| Project name                                   | Description                 |
|:-----------------------------------------------|:---------------------------:|
| (none)                                         | -                           |

### Aggregate NuGet packages modifications across all projects

| Package Name                              | Current Version | New Version | Description                                   |
|:------------------------------------------|:---------------:|:-----------:|:----------------------------------------------|
| Microsoft.Extensions.Configuration        | 6.0.1           | 10.0.16     | Recommended for .NET 10.0                     |
| Microsoft.Extensions.DependencyInjection  | 6.0.0           | 10.0.16     | Recommended for .NET 10.0                     |
| Newtonsoft.Json                           | 13.0.1;13.0.2   | 13.0.4      | Recommended for .NET 10.0                     |
| System.Resources.Extensions               | 6.0.0           | 10.0.16     | Recommended for .NET 10.0                     |

### Project upgrade details

#### SysBot.Base\SysBot.Base.csproj modifications

NuGet packages changes:
  - Newtonsoft.Json should be updated from `13.0.1` to `13.0.4` (*recommended for .NET 10.0*)

#### SysBot.Pokemon\SysBot.Pokemon.csproj modifications

NuGet packages changes:
  - Newtonsoft.Json should be updated from `13.0.1` to `13.0.4` (*recommended for .NET 10.0*)

#### SysBot.Pokemon.Discord\SysBot.Pokemon.Discord.csproj modifications

Project properties changes:
  - Target frameworks should be changed from `netstandard2.0;net47` to `netstandard2.0;net47;net10.0`

NuGet packages changes:
  - Microsoft.Extensions.Configuration should be updated from `6.0.1` to `10.0.16` (*recommended for .NET 10.0*)
  - Microsoft.Extensions.DependencyInjection should be updated from `6.0.0` to `10.0.16` (*recommended for .NET 10.0*)
  - Newtonsoft.Json should be updated from `13.0.1` to `13.0.4` (*recommended for .NET 10.0*)

#### SysBot.Pokemon.ConsoleApp\SysBot.Pokemon.ConsoleApp.csproj modifications

Project properties changes:
  - Target framework should be changed from `net47` to `net10.0`

NuGet packages changes:
  - Newtonsoft.Json should be updated from `13.0.2` to `13.0.4` (*recommended for .NET 10.0*)

#### SysBot.Pokemon.WinForms\SysBot.Pokemon.WinForms.csproj modifications

Project properties changes:
  - Target framework should be changed from `net47` to `net10.0-windows`

NuGet packages changes:
  - Newtonsoft.Json should be updated from `13.0.2` to `13.0.4` (*recommended for .NET 10.0*)
  - System.Resources.Extensions should be updated from `6.0.0` to `10.0.16` (*recommended for .NET 10.0*)

Other changes:
  - Set `LangVersion` to `14.0` where needed (default for .NET 10).
