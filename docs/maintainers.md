# Maintainer guide

## Review a change

Use a branch based on `master`. Reproduce the report with synthetic inputs, inspect resulting Open XML as well as logs, and run the [contributor checks](../CONTRIBUTING.md). Confirm CI on Ubuntu and Windows for the same commit. For rendering changes, record the Word version and results of opening a copy and accepting and rejecting revisions. Use [private reporting](../SECURITY.md) for vulnerabilities.

Dependabot checks npm, NuGet and workflow actions weekly. Keep the Open XML SDK aligned in both projects. Review major changes separately. For optional PR assistance see [Codex review](codex.md#optional-pull-request-review).

## Release

1. Review and merge changes. Move the `Unreleased` changelog section to the chosen version and date, update links and refresh the release status in README. Commit that documentation. Select a version that reflects compatibility changes.
2. Check the npm package's Trusted Publisher: GitHub Actions, owner `farooquiowais`, repository `reality-ai`, workflow `publish.yml`, environment `npm`, direct **Allow npm publish** enabled. Verify any GitHub environment rules allow the intended tags. Do not configure a publish token. An expired or incorrect npm publisher must be recreated by an npm maintainer.
3. Use **Actions → Publish npm package → Run workflow** on `master` for a rehearsal. Manual dispatch performs all build and package checks but cannot publish. Inspect the `package` artifact.
4. From a clean, up-to-date checkout, `npm version minor -m "Release v%s"` (or `patch` for a compatible fix) bumps the manifest and lockfile and creates an annotated tag. The CLI derives its server version from that manifest. Run `npm run test-harness` and `npm run test:package`. Check the tag and commit identity before pushing `git push origin master --follow-tags`.
5. Inspect `gh run list --workflow publish.yml` and `gh run watch RUN_ID --exit-status`. Only tag pushes can start the OIDC job. It downloads and publishes the verified tarball without executing package scripts. Verify `npm view reality-ai-mcp version repository.url bin dist.attestations` before creating a GitHub release with `gh release create TAG --verify-tag --generate-notes`. Add the relevant changelog summary.

If a publish fails, check `npm view reality-ai-mcp@VERSION version` first. A successful registry upload is immutable. If the version is absent, review npm permissions and the publisher settings, then rerun the failed job while its artifact is available. A successful rehearsal alone cannot confirm OIDC authorization.
