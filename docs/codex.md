# Reviewing a DOCX with Codex

From a trusted checkout with Node.js, npm and the .NET 8 SDK:

```sh
npm ci
npm run build
codex mcp add reality_ai -- node "$PWD/reality-ai-mcp/dist/index.js"
codex mcp get reality_ai
```

Run Codex from the checkout. The repository skill is [`.agents/skills/docx-review/SKILL.md`](../.agents/skills/docx-review/SKILL.md). To reuse it in another project, copy the skill directory to that project's `.agents/skills/`. Keep the server registered with an absolute path. To remove it, run `codex mcp remove reality_ai`.

For a synthetic or approved document, try:

> $docx-review Read the Word contract at the absolute path I supplied. The two schedules contain identical payment clauses. In Schedule 2 only, change the deadline to 45 days and explain why in a Word comment. Preview the change first and report any skipped content.

The skill asks for authorization before writing a redline if you only requested a review. It reports partial and rejected edits explicitly. It requires the preview-capable version in this checkout. See the [API](api.md) for protocol details.

## Evaluate an edit plan

`npm run eval` creates a temporary two-schedule Word document and exercises both MCP tools. It checks the result against the expected paragraph, comment and exact revision text. It runs a reference plan without an API key.

To score a plan produced by your own agent:

1. Run `npm run --silent eval -- --prompt` to generate a task and annotated **synthetic** input.
2. Ask the agent to respond with `{"operations":[...]}` as plain JSON. Save its response outside the repository.
3. Run `npm run eval -- /absolute/path/to/response.json`. Only the operations are used. The evaluator regenerates its own input and obtains fresh artifact paths.

A pass requires the correct schedule, a successful preview, exactly one rewrite with an attached comment, deletion of `30`, insertion of `45`, an untouched first clause, zero schema findings, and a byte-identical source. The check does not rate the legal quality of the explanation. Reference and candidate runs are labeled separately.

## Optional pull request review

The [Codex review workflow](../.github/workflows/codex-review.yml) reads a PR patch as data against the trusted base checkout. It runs with read-only repository permissions, a read-only Codex profile and the action's `drop-sudo` isolation. Its findings are stored in a seven-day artifact, `codex-review`. No PR code is run by this workflow.

1. Add a project-scoped `OPENAI_API_KEY` in GitHub **Settings → Secrets and variables → Actions**. API usage is billable. No key is needed for local tests.
2. Choose **Actions → Codex review → Run workflow** on `master` and supply a PR number. Review the report before acting on findings.
3. To opt in to automatic runs on non-draft, same-repo PRs by the owner, set the Actions variable `CODEX_REVIEW` to `true`. Remove it to return to manual review. Fork contributions can be reviewed manually by a maintainer.
