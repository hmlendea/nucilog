# NuciLog Architecture Documentation

## Overview

NuciLog is a lightweight structured logging library for .NET applications. It provides console and optional file output with configurable formatting, log levels, and dependency injection integration.

## Repository Structure

```
NuciLog/
├── NuciLog.slnx                   # Solution file
├── NuciLog/                       # Main project
│   ├── NuciLog.csproj             # Project file (net10.0)
│   ├── NuciLogger.cs              # Core logger implementation
│   ├── ServiceCollectionExtensions.cs  # DI registration
│   └── Configuration/
│       └── NuciLoggerSettings.cs  # Configuration model
├── NuciLog.UnitTests/             # Behavioural unit tests
├── NuciLog.IntegrationTests/      # End-to-end integration tests
├── NuciLog.ArchitectureTests/     # Architecture and convention fitness tests
├── .github/workflows/dotnet.yml   # CI pipeline
├── .github/workflows/security.yml # CodeQL and vulnerable-package scan
├── .github/dependabot.yml         # Weekly NuGet dependency updates
├── README.md                      # User documentation
├── LICENSE                        # GPL-3.0-or-later
└── docs/                          # This documentation
```

## Core Components

### 1. NuciLogger (NuciLog/NuciLogger.cs)

**Purpose**: Core logging implementation that writes formatted log entries to console and optionally to file.

**Inheritance**: Inherits from `NuciLog.Core.Logger` (external package)

**Constructor**: `NuciLogger(NuciLoggerSettings settings)` - receives configuration via DI

**Key Method**: `WriteLog(LogLevel level, Func<string> logMessage)` - overridden from base class

**Execution Flow**:
1. Check if log level exceeds configured minimum → return early if so
2. Generate timestamp using `DateTime.Now` and configured `TimestampFormat`
3. Convert log level to uppercase string
4. Format log line using `LogLineFormat` with placeholders:
   - `{0}` = timestamp
   - `{1}` = source context (from base class)
   - `{2}` = log level
   - `{3}` = message (from `logMessage()` delegate)
5. Write to console via `NuciConsole.WriteLine()` (from NuciCLI package)
6. If file output enabled and path configured → append to file with newline

**Dependencies**:
- `NuciLog.Configuration.NuciLoggerSettings` - configuration
- `NuciLog.Core.LogLevel` - log level enum
- `NuciCLI.NuciConsole` - console output
- `System.IO.File` - file output

**State**: Stateless apart from a dedicated private write lock; settings are read-only after construction

**Thread Safety**: Thread-safe; every write is serialised by a private lock object, so concurrent calls cannot interleave log lines or fail with a sharing violation

### 2. NuciLoggerSettings (NuciLog/Configuration/NuciLoggerSettings.cs)

**Purpose**: Configuration model bound from `appsettings.json` section `nuciLoggerSettings`

**Properties**:
| Property | Type | Default | Description |
|----------|------|---------|-------------|
| TimestampFormat | string | `"yyyy'-'MM'-'dd'T'HH':'mm':'ss.fffffffK"` | DateTime.ToString format |
| LogLineFormat | string | `"{0}｜{1}｜{2}｜{3}"` | Format with 4 placeholders |
| LogFilePath | string | `"logfile.log"` | File output destination |
| MinimumLevel | LogLevel | `LogLevel.Info` | Minimum log level to write |
| IsFileOutputEnabled | bool | `true` | Enable/disable file output |

**LogLevel Enum** (from NuciLog.Core): Trace, Debug, Info, Warning, Error, Critical, None

### 3. ServiceCollectionExtensions (NuciLog/ServiceCollectionExtensions.cs)

**Purpose**: DI registration helpers for ASP.NET Core / Generic Host

**Methods**:
- `AddNuciLoggerSettings(IServiceCollection, IConfiguration)` - Registers settings and returns `IServiceCollection`
  - Binds `NuciLoggerSettings` from configuration section named `NuciLoggerSettings`
  - Registers settings as singleton via `IOptions<NuciLoggerSettings>`
  - Also registers concrete `NuciLoggerSettings` instance as singleton for direct injection

**Usage Pattern**:
```csharp
builder.Services
    .AddNuciLoggerSettings(builder.Configuration)
    .AddSingleton<NuciLogger>();
```

## Dependency Graph

```
NuciLog (net10.0)
├── Microsoft.Extensions.Configuration.Abstractions (11.0.1)
├── Microsoft.Extensions.DependencyInjection.Abstractions (11.0.1)
├── Microsoft.Extensions.Options.ConfigurationExtensions (11.0.1)
├── Microsoft.SourceLink.GitHub (11.0.101) - dev only
├── NuciCLI (3.0.4) - provides NuciConsole
└── NuciLog.Core (3.1.2) - provides Logger base class & LogLevel enum
```

## Configuration Flow

```
appsettings.json
    ↓
IConfiguration.GetSection("NuciLoggerSettings")
    ↓
services.Configure<NuciLoggerSettings>(...)
    ↓
IOptions<NuciLoggerSettings> → NuciLoggerSettings instance
    ↓
NuciLogger constructor (via DI)
    ↓
NuciLogger.WriteLog() uses settings
```

## Logging Pipeline

```
Consumer calls logger.Log(level, messageFunc)
    ↓
Logger base class (NuciLog.Core) → calls WriteLog(level, messageFunc)
    ↓
NuciLogger.WriteLog() override
    ↓
lock (writeLock)  // serialises every entry
    ↓
Level check: if (level > settings.MinimumLevel) return
    ↓
timestamp = DateTime.Now.ToString(settings.TimestampFormat)
logLevel = level.ToString().ToUpper()
formatted = string.Format(settings.LogLineFormat, timestamp, SourceContext, logLevel, messageFunc())
    ↓
NuciConsole.WriteLine(formatted)  // Always to console
    ↓
if (settings.IsFileOutputEnabled && !string.IsNullOrWhiteSpace(settings.LogFilePath))
    File.AppendAllText(settings.LogFilePath, formatted + Environment.NewLine)
```

## Key Design Decisions

1. **Inheritance from NuciLog.Core.Logger** - Uses external base class for common logging infrastructure
2. **Func<string> for message** - Lazy evaluation avoids string allocation when log level filtered out
3. **SourceContext from base class** - Set via `WithSourceContext()` fluent method on base Logger
4. **NuciConsole for output** - Uses NuciCLI package for console writing (supports colors, etc.)
5. **File.AppendAllText under a write lock** - Simple atomic append under a private lock; no buffering or async I/O; rotates by calendar day
6. **Settings as singleton** - Configuration bound once at startup, immutable thereafter

## Integration Points

### ASP.NET Core / Generic Host
```csharp
builder.Services
    .AddNuciLoggerSettings(builder.Configuration)
    .AddSingleton<NuciLogger>();
```

### Direct Usage
```csharp
var logger = new NuciLogger(new NuciLoggerSettings { ... });
logger.WithSourceContext("MyComponent").Log(LogLevel.Info, () => "Message");
```

## CI/CD Pipeline (.github/workflows/dotnet.yml)

**Triggers**: Push/PR to master branch

**Jobs**:
- Build: Determine the .NET version from `NuciLog/NuciLog.csproj` → Restore → Build → Test on Linux (`ubuntu-latest`), Mac (`macos-latest`), and Windows (`windows-latest`) with the derived .NET version

**Tests**: `NuciLog.UnitTests` covers the logger and settings behaviour; `NuciLog.IntegrationTests` exercises configuration binding, dependency injection, console output, file output, rotation, retention, failure handling, and concurrency end to end; `NuciLog.ArchitectureTests` enforces the dependency, source, project, and solution conventions.

## Security Scan (.github/workflows/security.yml)

**Triggers**: Push and pull request to master, plus a weekly schedule (Sundays at 00:00 UTC)

**Job**: Security Scan on ubuntu-latest with .NET 10.0.x

**Steps**: Restore → Vulnerable package check (`dotnet list package --vulnerable --include-transitive`) → CodeQL init (csharp) → Build → CodeQL analyse (SARIF uploaded to GitHub Code Scanning via `security-events: write`)

## Dependency Updates (.github/dependabot.yml)

**Cadence**: Weekly (`nuget` ecosystem, repository root)

**Operations**: Opens pull requests that refresh NuGet package references, grouping test dependencies (`coverlet.collector`, `Microsoft.CodeAnalysis.CSharp`, `Microsoft.NET.Test.Sdk`, `Moq`, `NUnit`, `NUnit3TestAdapter`, `TngTech.ArchUnitNET.NUnit`) into a single pull request; up to ten pull requests may remain open concurrently, and commits carry the `deps` prefix. Every pull request is validated by the `.NET` workflow.

## Versioning & Packaging

- **Target Framework**: net10.0
- **Version**: 1.2.1 (in csproj)
- **Package**: NuGet (NuciLog)
- **License**: GPL-3.0-or-later
- **Symbols**: Included (SourceLink enabled)
- **Authors**: Horațiu Mlendea

## External Dependencies

| Package | Purpose | Version |
|---------|---------|---------|
| NuciLog.Core | Base Logger class, LogLevel enum | 3.1.2 |
| NuciCLI | NuciConsole for colored console output | 3.0.4 |
| Microsoft.Extensions.* | DI, Configuration, Options | 11.0.1 |
| Microsoft.SourceLink.GitHub | Source linking for NuGet | 11.0.101 |

## Known Limitations

1. **Date-based log rotation** - Renames the previous file with a `yyyyMMdd` suffix on the first write of a new day; the current file holds only today's entries, with optional retention via `MaximumRetainedLogFiles`
2. **No async I/O** - File writes are synchronous blocking
3. **No structured logging** - Output is formatted string, not structured data
4. **No log filtering by source** - Only global minimum level
5. **Test coverage limited to unit, integration, and architecture tests** - No performance or consumer end-to-end tests
6. **Shared `SourceContext`** - Log writes are serialised by a private write lock, but `SourceContext` remains mutable shared state on a singleton logger
7. **DateTime.Now** - Uses local time, not UTC; no ILogger abstraction