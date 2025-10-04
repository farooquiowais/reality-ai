Project Dependencies
This document outlines the key .NET libraries (NuGet packages) used in the document conversion and content insertion tools.

1. Document Conversion Tool (docx-md-bookmarks)
This tool is responsible for reading a .docx file and creating the bookmarked version, the markdown file, and the JSON sidecar. It has one primary dependency.

DocumentFormat.OpenXml

What it does: This is the official Microsoft library for working directly with Office files like .docx. It allows the code to read the document's structure, find all the paragraphs, and insert the bookmarks needed for the next step. It's the engine that powers all the document manipulation.

2. Content Insertion Tool (apply-ops)
This tool takes the files from the conversion step and applies the edits. It uses a few more libraries to handle its different tasks.

DocumentFormat.OpenXml

What it does: Just like in the first tool, this is used to open, modify, and save the .docx file. It's what allows the code to add the tracked changes (<w:ins>, <w:del>) and comments.

System.CommandLine

What it does: This package makes it easy to create professional command-line tools. It handles all the logic for parsing arguments like --input, --sidecar, --ops, and showing helpful error messages if you forget one.

System.Text.Json

What it does: This is the standard .NET library for reading and writing JSON files. It's used to load the information from your .sidecar.json and ops.json files, and to write the final .log file.

DiffPlex

What it does: This is a special library for comparing two pieces of text and finding the differences. The apply-ops tool uses it for the REWRITE_PARAGRAPH operation to create a "minimal diff," ensuring that only the specific words that have changed are marked, rather than the entire paragraph.