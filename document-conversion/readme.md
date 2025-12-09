# **Documentation: Stage 1 \- Document Conversion**

## **1\. Overview**

The document-conversion pipeline is the crucial first stage of our content processing system. Its primary purpose is to take a source .docx file and convert it into a set of stable, machine-readable artifacts.

These artifacts serve two functions:

1. **AI Processing:** To create a clean, simple Markdown (.md) representation of the document for an LLM to analyze.  
2. **Content Insertion:** To create a robust mapping (.sidecar.json and \_with\_bookmarks.docx) that *enables* a future process to reliably apply AI-generated suggestions back into the document.

This process is designed to be **stable and verifiable**, ensuring that we can always trace content from the source DOCX to its machine-readable formats and back again.

## **2\. The Conversion & Validation Flow (ASCII)**

This diagram shows the complete flow for *this stage*, from a single source document to the validated set of output artifacts. The main script (run\_docx\_md\_validation.sh) performs two distinct steps internally.

                               \+-----------------------------+  
                               |   Source.docx (Original)    |  
                               \+-----------------------------+  
                                             |  
                                             |  
              \+------------------------------V------------------------------+  
              |     \`run\_docx\_md\_validation.sh\` (Main Script)               |  
              |-------------------------------------------------------------|  
              | \*\*Step 2.1: CONVERT (via \`convert-md\`)\*\* |  
              |   \- Reads \`Source.docx\`.                                    |  
              |   \- Injects bookmarks into a copy.                          |  
              |   \- Generates:                                              |  
              |     1\. \`\_with\_bookmarks.docx\` (Injected with IDs)           |  
              |     2\. \`.sidecar.json\`        (ID \-\> Location Map)          |  
              |     3\. \`.md\`                  (For AI Analysis)             |  
              |     4\. \`.planned.json\`        (Validation file)             |  
              |                                                             |  
              | \*\*Step 2.2: EXTRACT (via \`extract-bookmarks\`)\*\* |  
              |   \- Reads the new \`\_with\_bookmarks.docx\`.                   |  
              |   \- Generates:                                              |  
              |     5\. \`.actual.json\`         (Validation file)             |  
              |                                                             |  
              | \*\*Step 2.3: VALIDATE (Internal check)\*\* |  
              |   \- Compares \`.planned\` vs \`.actual\` vs \`.sidecar\` vs \`.md\` |  
              |   \- Ensures all bookmark IDs match perfectly.               |  
              \+-------------------------------------------------------------+  
                                             |  
                                             |  
           \+---------------------------------V---------------------------------+  
           |          Final, Validated Artifacts (Ready for next stage)        |  
           \+-------------------------------------------------------------------+

## **3\. Key Artifacts Explained**

The convert-md and extract-bookmarks commands generate a set of files. Each has a specific role.

| File | Purpose | Used By |
| :---- | :---- | :---- |
| **\_with\_bookmarks.docx** | A **copy** of the original .docx, but with our stable, unique bookmark IDs (BMK\_...) invisibly injected at the start and end of every paragraph and heading. | **Next Pipeline Stage** (content-insersion) |
| **.sidecar.json** | A JSON dictionary that acts as a **map** and **validation manifest**. It links every bookmarkId to its structural location. | **Next Pipeline Stage** (content-insersion) |
| **.md** | A simplified **Markdown version** of the document. Each paragraph is prefixed with its \[\[bookmarkId\]\]. | **AI / LLM** (For analysis and generating edits) |
| **.planned.json** | A JSON list of all bookmarks the IrBuilder *intended* to create. This is a validation file. | **This Script** (For validation) |
| **.actual.json** | A JSON list of all bookmarks *actually* extracted from the final \_with\_bookmarks.docx. | **This Script** (For validation) |

### **3.1 A Deeper Look at the JSON Artifacts**

#### **\[filename\].sidecar.json**

This file is the **"map"** or **"blueprint"** for the *next* pipeline stage (content-insersion). It serves two critical functions:

1. **Fail-Fast Validation (Most Important):** Before the apply-ops tool tries to search the complex .docx file, it *first* checks if the id from an operation (e.g., from an ops.json file) exists as a key in the sidecar.json.  
   * **If the ID is NOT in the sidecar:** The operation is **immediately rejected**. This is an extremely fast, low-cost way to prevent the system from wasting time searching the entire DOCX for a bookmark that doesn't exist (perhaps because the ops.json is from an older version of the document).  
   * **If the ID is in the sidecar:** The tool knows it's a valid ID and proceeds to find it in the .docx.  
2. **Structural Map:** It provides the logical location (SectionIndex, ParagraphIndex) for every ID. This allows the apply-ops tool to intelligently sort operations (e.g., perform deletes before inserts in the same section) to prevent errors.

**Example:**

{  
  "Index": {  
    "BMK\_P\_sec0-0\_57917f670e0017b2": {  
      "Kind": "paragraph",  
      "SectionIndex": 0,  
      "ParagraphIndex": 0  
    },  
    "BMK\_H\_sec0-5\_8f40e64f8861494e": {  
      "Kind": "heading",  
      "SectionIndex": 0,  
      "Level": 5  
    }  
  }  
}

* BMK\_...: The unique Bookmark ID (the "key").  
* Kind: "paragraph" or "heading".  
* SectionIndex: The document section (based on headings).  
* ParagraphIndex: The paragraph number within that section.

#### **\[filename\].planned.json & \[filename\].actual.json**

These two files are simple **"lists"** used *only* for validation *within this stage*. They both have the exact same format.

* .planned.json is what the IrBuilder *intended* to create.  
* .actual.json is what the Exporter *actually read back* from the .docx.  
* The run\_docx\_md\_validation.sh script checks that these two files are identical, proving the conversion was successful.

**Example:**

{  
  "Entries": \[  
    {  
      "Id": "BMK\_P\_sec0-0\_57917f670e0017b2",  
      "Text": "SCOPE OF WORK:"  
    },  
    {  
      "Id": "BMK\_P\_sec0-1\_0260982f2b7d48ee",  
      "Text": "Design of connections."  
    }  
  \]  
}

* Id: The unique Bookmark ID.  
* Text: The canonical (cleaned-up) text of that paragraph.

## **Note: You'll also see JSON files in the test-harness/ folder (like PEB\_DRAFT.json). Those are different\! They define the *operations* for the AI and are used as *inputs* for the next pipeline stage, content-insertion. We'll cover them in that section's documentation.**

## **4\. Design Decision: The Bookmark ID Approach**

A new member's first question is often: **"Why this complex bookmark system? Why not just find the paragraph text, or track the raw XML 'runid's?"**

This was a critical design decision, and you've hit on the exact reasons why.

### **The Problem: Reliability**

The core challenge is: how do you reliably apply an AI's suggested edit (e.g., "delete paragraph X") to a .docx file *after* the AI has seen it?

### **Alternative (Bad) Approaches**

1. **Text Matching:**  
   * **How it works:** Find the exact text "The quick brown fox" in the DOCX and replace it.  
   * **Why it fails:** This is extremely brittle. It breaks on typos, duplicate text, or complex formatting.  
2. **Positional Indexing:**  
   * **How it works:** Tell the AI to "rewrite paragraph 52."  
   * **Why it fails:** If a user adds *one* new paragraph at the start, every subsequent index is wrong. Paragraph 52 becomes paragraph 53\.  
3. **Low-Level runid Tracking:**  
   * **How it works:** Track the internal XML IDs (like w:rsidR) for each \<w:r\> (a "run" of text).  
   * **Why it fails:** This is the most fragile method. Microsoft Word constantly splits, merges, and modifies these \<w:r\> tags and their IDs during normal operation. Simply bolding one word can split one run into three, causing all subsequent IDs to "drift" and become useless.

### **Our Solution: High-Level, Stable Bookmark IDs**

We solved this by creating a **stable, high-level anchor** for every piece of content.

1. **Generation (IrBuilder.cs):**  
   * We generate a unique ID for each entire paragraph (or heading). This ID is based on its content hash, section, and position:  
     BMK\_P\_sec{sectionIdx}-{paraIdxInSection}\_{Hash16(text)}  
   * This ID is **stable**. As long as the paragraph's text doesn't change, its ID will always be the same.  
2. **Injection (IrBuilder.cs):**  
   * We inject this ID as a native Word bookmark (e.g., \<w:bookmarkStart w:name="BMK\_..."/\>) that "wraps" the entire paragraph.  
   * By targeting the whole paragraph, we treat it as a single, atomic unit. We don't care if Word splits the text into 1 or 100 \<w:r\> tags inside that bookmark.  
3. **Usage (The "Aha\!" Moment):**  
   * AI Side: The AI only sees the clean .md file with the high-level ID:  
     \[\[BMK\_P\_sec0-1\_0260982f2b7d48ee\]\] Design of connections.  
   * **AI Output:** When the AI suggests an edit, it references this stable ID:  
     {  
       "id": "BMK\_P\_sec11-1\_f05c14de",  
       "type": "REWRITE\_PARAGRAPH",  
       "newText": "...",  
       "comment": "Grammar Fix..."  
     }

   * **Insertion Side (Next Stage):** The next pipeline stage doesn't do *any* text searching or fragile ID tracking. It follows a safe process:  
     1. **Validate:** Take the id ("BMK\_P\_sec11-1...") and check if it exists in the sidecar.json. If not, reject it.  
     2. **Locate:** *Now* it finds the \<w:bookmarkStart\> tag in the \_with\_bookmarks.docx with that *exact name*.  
     3. **Apply:** It applies the operation (rewrite, delete, comment) to the paragraph associated with that bookmark.

**This approach is robust.** It doesn't care about formatting, document reflows, or Word's internal XML changes. It links an abstract AI suggestion directly to a stable, high-level anchor in the document, which is the key to the entire system's reliability.

## **5\. How to Run (Onboarding)**

### **Run the Conversion**

The primary script for this stage is run\_docx\_md\_validation.sh.

\# From the /document-conversion/ directory  
./run\_docx\_md\_validation.sh /path/to/your/Source.docx

This script does all the work for you:

1. Calls dotnet run \-- convert-md ... to generate the four primary artifacts (.docx, .sidecar.json, .md, .planned.json).  
2. Calls dotnet run \-- extract-bookmarks ... on the new .docx to create the .actual.json.  
3. Performs the full validation by comparing all file IDs to ensure 100% consistency.

The outputs are saved to document-conversion/outputs/\<Your\_Document\_Name\>/\<Timestamp\>/ and are now ready for the next stage of the pipeline.

## **6\. Code Deep-Dive**

For a new developer, here are the most important files in /document-conversion/docx-md-bookmarks/:

* **IrBuilder.cs (The Heart):**  
  * This is the most complex and important file.  
  * Build(): Opens the source DOCX.  
  * Iterates through all Paragraph elements in the document Body.  
  * TryGetHeadingLevel(): Differentiates headings from normal paragraphs.  
  * Hash16(): Generates the stable content hash for the ID.  
  * InsertBookmark(): Injects the \<w:bookmarkStart\> and \<w:bookmarkEnd\> tags into the DOCX.  
  * Builds the DocumentIr (the in-memory representation) and the SidecarIndex map.  
* **MarkdownRenderer.cs (The Formatter):**  
  * A simple class that takes the DocumentIr from the IrBuilder.  
  * Renders the compact \[\[BOOKMARK\_ID\]\] Text... format.  
* **Exporter.cs (The Orchestrator):**  
  * ExportToMarkdownAndSidecar(): Calls IrBuilder.Build() and MarkdownRenderer.RenderCompact() and writes the files to disk.  
  * ExtractBookmarks(): Implements the logic for the extract-bookmarks command. It opens a bookmarked DOCX, finds all BookmarkStart tags, and extracts their name and text content.  
* **Program.cs (The Entry Point):**  
  * A simple C\# command-line application.  
  * Defines the two public commands: convert-md and extract-bookmarks.
