# Code signing policy

Nias Workshop Diagnostic Tool is a free, open-source (MIT) Windows diagnostics
application. Official release executables are code signed so users can verify
that a binary was built from this repository's source code.

## Signing attribution

Free code signing provided by [SignPath.io](https://about.signpath.io), certificate by [SignPath Foundation](https://signpath.org).

Official release builds signed through SignPath Foundation show **SignPath
Foundation** as the verified publisher.

## What gets signed

- **Release executable:** `Nias-Workshop-Diagnostic-Tool.exe`, built from this
  repository's [`source`](https://github.com/Giampanos/Nias-Workshop-Crash-Diagnostic-Tool/tree/source)
  branch by the GitHub Actions workflow
  [`.github/workflows/build.yml`](https://github.com/Giampanos/Nias-Workshop-Crash-Diagnostic-Tool/blob/source/.github/workflows/build.yml)
  on a GitHub-hosted Windows runner.
- Only automated builds produced by that workflow are submitted to SignPath.io
  for signing.
- No other binaries, installers, or third-party files are signed under this
  project.
- Signed executables are distributed on
  [GitHub Releases](https://github.com/Giampanos/Nias-Workshop-Crash-Diagnostic-Tool/releases).

The project is applying to the SignPath Foundation for free code signing.
Until that application is approved, builds are signed with the project's
self-signed development certificate (`CN=Nias Workshop`), which is only trusted
on machines where that certificate has been installed.

## Build and signing process

- Source code, build scripts, and CI configuration live in this public
  repository and are maintained by the project team.
- GitHub Actions compiles the application with `build.ps1`, runs the test suite
  with `test.ps1`, and uploads the resulting executable.
- For an official signed release, the workflow-built executable is submitted to
  SignPath.io. SignPath verifies that the artifact comes from an automated build
  of this repository, and signing uses the SignPath Foundation certificate with
  the private key held in SignPath's hardware security module (HSM).
- Every signing request must be manually approved by a project approver.
- No private signing key is stored in this repository or in CI secrets.

## Team roles

This is a single-maintainer project. All team members use multi-factor
authentication (MFA) for GitHub and SignPath access.

- **Authors** (trusted to modify the source code without additional reviews):
  [@Giampanos](https://github.com/Giampanos) (repository owner and sole
  committer).
- **Reviewers** (review changes proposed by people who are not committers):
  [@Giampanos](https://github.com/Giampanos). Every pull request or other
  external contribution must be reviewed by the maintainer before it is merged.
- **Approvers** (approve each signing request and release):
  [@Giampanos](https://github.com/Giampanos).

If the team grows, these roles and their members will be updated on this page.

## Privacy

This program will not transfer any information to other networked systems
unless specifically requested by the user or the person installing or operating
it.

The application runs locally and read-only with no accounts, telemetry, or
analytics; see the [Privacy section](README.md#privacy) of the README. It opens
a web page only when the user explicitly clicks a tool or driver-search link.
It uses only the in-box .NET Framework 4.x runtime and includes no third-party
components or services that collect or transmit data.
