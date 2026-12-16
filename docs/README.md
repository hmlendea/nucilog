# NuciLog Documentation Index

## Overview

This documentation provides a comprehensive, implementation-grounded reference for the NuciLog repository. All documents are derived from direct source code analysis, build inspection, and execution tracing.

**Repository**: https://github.com/hmlendea/nucilog
**Version**: 1.2.1
**Target Framework**: net10.0
**License**: GPL-3.0-or-later

---

## Documentation Files

| File | Purpose | Audience |
|------|---------|----------|
| [architecture.md](architecture.md) | System architecture, components, dependency graph, design decisions | Architects, maintainers |
| [implementation.md](implementation.md) | Line-by-line source code analysis, call graphs, thread safety | Developers, debuggers |
| [capabilities.md](capabilities.md) | Feature matrix, configuration reference, integration scenarios | Users, integrators |
| [execution-flows.md](execution-flows.md) | End-to-end execution traces, sequence diagrams, error flows | Debuggers, performance analysts |
| [dependencies.md](dependencies.md) | Complete dependency tree, licenses, versions, compatibility | Security, DevOps, maintainers |
| [testing.md](testing.md) | Test specifications, coverage targets, test utilities | QA, developers |

---

## Quick Reference

### Core Components

| Component | File | Responsibility |
|-----------|------|----------------|
| `NuciLogger` | `NuciLog/NuciLogger.cs` | Core logging implementation |
| `NuciLoggerSettings` | `NuciLog/Configuration/NuciLoggerSettings.cs` | Configuration model |
| `ServiceCollectionExtensions` | `NuciLog/ServiceCollectionExtensions.cs` | DI registration |

### Key Types

| Type | Source | Description |
|------|--------|-------------|
| `Logger` (base) | NuciLog.Core | Abstract base with `SourceContext`, `WithSourceContext()`, `Log()` |
| `LogLevel` (enum) | NuciLog.Core | Trace, Debug, Info, Warning, Error, Critical, None |
| `NuciConsole` | NuciCLI | Colored console output |

### Configuration Schema

```json
{
  "nuciLoggerSettings": {
    "timestampFormat": "yyyy'-'MM'-'dd'T'HH':'mm':'ss.fffffffK",
    "logLineFormat": "{0}｜{1}｜{2}｜{3}",
    "logFilePath": "logfile.log",
    "minimumLevel": "Info",
    "isFileOutputEnabled": true,
    "maximumRetainedLogFiles": 7,
    "isWriteFailureTolerated": false
  }
}
```

### DI Registration

```csharp
builder.Services
    .AddNuciLoggerSettings(builder.Configuration)
    .AddSingleton<NuciLogger>();
```

### Usage Pattern

```csharp
public sealed class MyService
{
    readonly NuciLogger _logger;

    public MyService(NuciLogger logger)
    {
        _logger = logger.WithSourceContext(nameof(MyService));
    }

    public void DoWork()
    {
        _logger.Log(LogLevel.Info, () => "Work started");
    }
}
```

---

## Architecture Summary

```
┌─────────────────────────────────────────────────────────────┐
│                      NuciLog (net10.0)                       │
├─────────────────────────────────────────────────────────────┤
│  NuciLogger (sealed)                                        │
│  ├── Inherits: NuciLog.Core.Logger                          │
│  ├── Constructor: NuciLoggerSettings                        │
│  └── Override: WriteLog(LogLevel, Func<string>)             │
├─────────────────────────────────────────────────────────────┤
│  NuciLoggerSettings (sealed)                                │
│  ├── TimestampFormat, LogLineFormat, LogFilePath            │
│  ├── MinimumLevel (LogLevel), IsFileOutputEnabled           │
│  └── Constructor defaults                                   │
├─────────────────────────────────────────────────────────────┤
│  ServiceCollectionExtensions (static)                       │
│  └── AddNuciLoggerSettings(IServiceCollection, IConfiguration)│
└─────────────────────────────────────────────────────────────┘
```

### Dependency Flow

```
appsettings.json
    → IConfiguration
    → services.Configure<NuciLoggerSettings>
    → IOptions<NuciLoggerSettings>
    → NuciLoggerSettings (singleton)
    → NuciLogger constructor
    → NuciLogger.WriteLog()
        → NuciConsole.WriteLine()  [Console]
        → File.AppendAllText()     [File, conditional]
```

---

## Critical Implementation Details

### 1. Lazy Message Evaluation
```csharp
// Message func ONLY called if level passes filter
if (level > settings.MinimumLevel) return;  // func never invoked
string formatted = string.Format(..., logMessage());  // func called here
```

### 2. Level Filter Semantics
```csharp
// STRICTLY GREATER THAN
if (level > settings.MinimumLevel) return;

// MinimumLevel=Info(2) → logs Warning(3), Error(4), Critical(5)
// MinimumLevel=Debug(1) → logs Info(2), Warning(3), Error(4), Critical(5)
```

### 3. Format Placeholders
| Index | Value |
|-------|-------|
| `{0}` | Timestamp (formatted) |
| `{1}` | SourceContext |
| `{2}` | LogLevel (uppercase) |
| `{3}` | Message (from func) |

### 4. Thread Safety
- **Thread-safe per logger instance**: `WriteLog` is serialised by a private `writeLock`
- **File I/O**: `File.AppendAllText` and `NuciConsole.WriteLine` run while the lock is held, so entries never interleave or fail with a sharing violation
- **SourceContext**: still mutable shared state; use one logger per context when contexts differ

### 5. Error Handling
- **No try/catch** in `WriteLog`
- All exceptions propagate: `FormatException`, `IOException`, `UnauthorizedAccessException`, user delegate exceptions

---

## Known Limitations

| Limitation | Impact | Workaround |
|------------|--------|------------|
| Date-based rotation | One archive per calendar day; no compression | Raise `MaximumRetainedLogFiles` or manage files externally |
| No async I/O | Blocks on file write | Custom logger override |
| No structured logging | Plain text only | Custom formatter |
| No source filtering | Global level only | Multiple loggers |
| No performance benchmarks | No overhead measurement | Measure externally |
| Context bleeding | Wrong source in logs | Per-context loggers |
| Local time only | No UTC option | Custom timestamp format |

**Note**: A logger instance serialises its own writes; separate instances that target the same file are not coordinated.

---

## Extension Points

1. **Inherit from NuciLogger** - Override `WriteLog` for custom sinks
2. **Replace NuciConsole** - Fork NuciCLI or wrap output
3. **Custom file writer** - Override to use `StreamWriter`, buffering, async
4. **Add properties to settings** - Extend `NuciLoggerSettings` and handle in `WriteLog`

---

## Build & Package

```bash
# Restore
dotnet restore

# Build (Debug)
dotnet build

# Build (Release)
dotnet build -c Release

# Pack
dotnet pack -c Release -o ./nupkg

# Test
dotnet test
```

**Output**: `NuciLog.1.2.1.nupkg` + `NuciLog.1.2.1.symbols.nupkg`

---

## CI/CD Pipeline

**File**: `.github/workflows/dotnet.yml`

**Triggers**: Push/PR to master

**Steps**:
1. Checkout
2. Determine the .NET version from `NuciLog/NuciLog.csproj` (`net10.0` → `10.0.x`)
3. Setup .NET with the derived version
4. Restore
5. Build
6. Test

**Matrix**: Linux (`ubuntu-latest`), Windows (`windows-latest`)

**File**: `.github/workflows/security.yml`

**Triggers**: Push/PR to master plus a weekly schedule (weekly code scanning)

**Steps**:
1. Checkout
2. Setup .NET 10.0.x
3. Restore
4. Vulnerable package check
5. CodeQL init (csharp)
6. Build
7. CodeQL analyse

**File**: `.github/dependabot.yml`

**Cadence**: Weekly

**Operations**: Opens NuGet dependency pull requests, grouping test dependencies into one pull request (`deps` commit prefix, ten open pull requests at most); the `.NET` workflow validates each pull request

**File**: `.github/workflows/github-release.yml`

**Triggers**: Published GitHub releases

**Steps**:
1. Checkout (with full history)
2. Determine the .NET version from `NuciLog/NuciLog.csproj` (`net10.0` → `10.0.x`)
3. Setup .NET with the derived version
4. Extract the version from the GitHub tag
5. Restore
6. Pack the NuGet package into `./nupkg`
7. Calculate the SHA256 checksum of the package
8. Upload the package to the GitHub Release with `gh release upload`
9. Append the SHA256 checksum to the release notes

**File**: `.github/workflows/nuget-release.yml`

**Triggers**: Published GitHub releases

**Steps**:
1. Checkout (with full history)
2. Setup .NET 10.0.x
3. Extract the version from the GitHub tag
4. Restore
5. Pack the NuGet package into `./nupkg`
6. NuGet login (OIDC to a temporary API key)
7. Publish the package to NuGet.org

---

## Version History

| Version | Date | Changes |
|---------|------|---------|
| 1.2.1 | 2026 | Current (net10.0, updated deps) |

---

## Related Packages (Same Author)

| Package | Version | Purpose |
|---------|---------|---------|
| NuciLog.Core | 3.1.2 | Base Logger, LogLevel |
| NuciCLI | 3.0.4 | NuciConsole, colored output |
| NuciExtensions | 6.0.2 | Extensions (via NuciCLI) |

---

## Documentation Maintenance

### When to Update

| Trigger | Documents to Update |
|---------|---------------------|
| New feature | capabilities.md, implementation.md, execution-flows.md |
| Bug fix | implementation.md, execution-flows.md, testing.md |
| Dependency update | dependencies.md, architecture.md |
| API change | All documents |
| Configuration change | capabilities.md, implementation.md, execution-flows.md |

### Validation Checklist

- [ ] All code references match current source
- [ ] Configuration examples match actual binding
- [ ] Version numbers consistent across docs
- [ ] Mermaid diagrams render correctly
- [ ] Cross-references valid
- [ ] No stale "TODO" or "FIXME" markers

---

## Navigation Guide

### For New Users
1. Start with [capabilities.md](capabilities.md) - feature overview
2. Read [architecture.md](architecture.md) - system structure
3. Check [README.md](../README.md) - quick start

### For Developers
1. [implementation.md](implementation.md) - source code detail
2. [execution-flows.md](execution-flows.md) - runtime behavior
3. [testing.md](testing.md) - test specifications

### For DevOps/Security
1. [dependencies.md](dependencies.md) - full dependency tree
2. [architecture.md](architecture.md) - deployment considerations

### For Debugging
1. [execution-flows.md](execution-flows.md) - trace execution
2. [implementation.md](implementation.md) - error paths
3. [testing.md](testing.md) - reproduction cases

---

## Repository Structure

```
nucilog/
├── .github/workflows/dotnet.yml          # CI
├── .github/workflows/github-release.yml  # GitHub Release package asset
├── .github/workflows/nuget-release.yml   # NuGet.org publishing
├── .github/workflows/security.yml        # Code scanning
├── .github/dependabot.yml          # Dependency updates
├── NuciLog.sln                     # Solution
├── NuciLog/                        # Main project
│   ├── NuciLog.csproj              # Project config
│   ├── NuciLogger.cs               # Core logger
│   ├── ServiceCollectionExtensions.cs  # DI
│   └── Configuration/
│       └── NuciLoggerSettings.cs   # Settings model
├── docs/                           # This documentation
│   ├── architecture.md
│   ├── capabilities.md
│   ├── dependencies.md
│   ├── execution-flows.md
│   ├── implementation.md
│   └── testing.md
├── README.md                       # User guide
├── LICENSE                         # GPL-3.0-or-later
└── .gitignore
```

---

## Contact & Support

- **Author**: Horațiu Mlendea
- **Repository**: https://github.com/hmlendea/nucilog
- **Issues**: https://github.com/hmlendea/nucilog/issues
- **Funding**: https://hmlendea.go.ro/fund.html
- **NuGet**: https://nuget.org/packages/NuciLog