# Changelog

All notable changes to this project will be documented here. The format is
based on [Keep a Changelog](https://keepachangelog.com/en/1.1.0/), and
versions follow [Semantic Versioning](https://semver.org/).

## [Unreleased]

## [0.2.0] - 2026-12-18

### Added

- `Mauve.Oci.TestSupport` is now published as a package. Its `OciTestRegistry`
  is an in-memory registry for offline tests of code that uses `Mauve.Oci`.

### Removed

- The empty `Mauve.Fleet.Tests` test directory.

## [0.1.0] - 2026-12-17

### Added

- First standalone release of `Mauve.Oci` and `Mauve.Oci.Storage`, extracted
  with their history from Mauve.Fleet: digest-pinned references, SHA-256 digest
  verification, bounded manifest and index resolution, image configuration
  parsing, the anonymous Bearer session with confined redirects, an
  address-checked HTTPS transport, verified blob transfer and strict anonymous
  image pull into `Mauve.Storage`.
