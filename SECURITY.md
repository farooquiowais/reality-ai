# Security Policy

Reality AI parses untrusted `.docx` / OpenXML packages, sidecar JSON, and
operation JSON, then invokes local .NET helpers to produce a redlined document.
We take the security of that boundary seriously.

## Supported versions

| Version | Supported |
| --- | --- |
| Latest published npm version | Yes |
| Earlier versions | Upgrade first |

Security fixes are made against the latest published release.

## Reporting a vulnerability

**Do not open a public GitHub issue for a suspected vulnerability.**

Report it privately through GitHub's private vulnerability reporting:

https://github.com/farooquiowais/reality-ai/security/advisories/new

Include as much of the following as is safe to share:

- Affected version or commit and your operating system, Node.js, and .NET SDK versions.
- A minimal reproducer: a synthetic or heavily redacted `.docx`, sidecar, operations JSON, or the exact MCP tool call.
- The observed impact (crash, hang, memory growth, unexpected file read/write, path escape, command execution, or data disclosure).
- Any suggested mitigation or patch.

**Never upload real customer contracts, confidential documents, credentials, or personal data.** Create a minimal synthetic document instead. The vulnerability report is private until coordinated disclosure.

If the private reporting form is unavailable, open a minimal public issue asking
the maintainer to provide a private channel, without disclosing vulnerability
details or exploit steps.

## Scope

Examples of in-scope issues include:

- XML external entity (XXE), DTD expansion, or unsafe XML parsing of OpenXML parts.
- ZIP or OpenXML decompression bombs, path traversal, malformed package entries, or other crafted `.docx` inputs causing excessive resource use.
- Arbitrary file read or write, unintended path resolution, or unsafe temporary-file handling in the MCP server or .NET helpers.
- Command injection or argument injection in helper subprocess calls.
- Crashes or sanitization failures that corrupt documents or bypass intended validation boundaries.

Out of scope for this policy:

- Vulnerabilities in Microsoft Word, the .NET runtime, or upstream NuGet/npm
  dependencies that do not cross this project's trust boundary. Report those
  upstream; you may also notify us if our usage makes the impact worse.
- Incorrect legal suggestions, model hallucination, or prompt-injection attempts
  that do not cross a security boundary. Report those as regular bugs using
  synthetic content.
- Testing against documents, accounts, or systems you do not own or have
  explicit permission to test.

## What to expect

We aim to acknowledge reports within 3 business days and provide a triage update
within 10 business days. Timelines for a fix depend on severity and complexity;
we will coordinate a disclosure date with you and credit reporters who wish to
be named. Please give us a reasonable opportunity to release a fix before
publishing details.

## Safe research

Good-faith research should use local, synthetic test files and avoid privacy
violations, denial of service against shared infrastructure, data destruction,
or social engineering. Report findings privately and do not retain or publish
third-party document contents.
