# Changelog

All notable changes to this package will be documented in this file.

The format is based on [Keep a Changelog](https://keepachangelog.com/en/1.1.0/), and this project adheres to [Semantic Versioning](https://semver.org/spec/v2.0.0.html).

## [3.0.0] - 2026-12-17

### Changed

- **Requires Unity 7, compiling with MSBuild (its default).** The assembly definitions are replaced by hand-written
  `Unity.Sdk` projects, one per assembly, each in a folder named after its assembly
  (`Vecerdi.CommandPalette/Vecerdi.CommandPalette.csproj`). Unity 6 is no longer supported.
- Assembly definitions can reference the package's assemblies, and scripts outside any assembly definition see them, as before
  the move to hand-written projects: the package's `Package.Build.targets` points Unity's generated projects at them.
