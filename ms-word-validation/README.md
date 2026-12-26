# Optional DOCX validator

`validate-docx.sh` checks DOCX ZIP structure, XML well-formedness, and Open XML
schema validity. It is a Bash utility, not part of the MCP runtime.

Requirements: Bash, `unzip`, `xmllint`, and the .NET SDK. Invoke it with a DOCX
file or a directory:

```sh
./ms-word-validation/validate-docx.sh "/path/to/document.docx"
./ms-word-validation/validate-docx.sh "/path/to/documents"
```

Paths are quoted and outputs are created below the current working directory.
On Windows, use Git Bash or WSL and install the listed command-line utilities.
Set `REALITY_AI_VALIDATOR_ROOT` to choose the directory used for the generated
Open XML validator project (defaults to `$HOME/.docx_openxml_validator_v3`).
