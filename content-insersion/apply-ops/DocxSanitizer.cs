using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Wordprocessing;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace ApplyOps
{
    /// <summary>
    /// Final pass sanitizer to fix known MS Word / OpenXML compliance issues:
    /// - non-compliant booleans:
    ///     * OnOffType: 0/1/true/false/on/off -> true/false
    ///     * tblHeader / cantSplit (OnOffOnlyType): -> on/off
    /// - non-compliant integer attributes (like 100.0 -> 100)
    /// - duplicate/missing w:id on tracked changes and tblGridChange
    /// </summary>
    public static class DocxSanitizer
    {
        private const string WordNs = "http://schemas.openxmlformats.org/wordprocessingml/2006/main";

        public static void Sanitize(WordprocessingDocument doc)
        {
            FixNonCompliantBooleans(doc);
            FixNonCompliantIntegers(doc);
            FixTrackedChangeIds(doc);
        }

        // ------------------------------------------------------------
        // Shared helper: all parts where these issues can live
        // ------------------------------------------------------------
        private static IEnumerable<OpenXmlPart> GetAllRelevantParts(WordprocessingDocument doc)
        {
            var mainPart = doc.MainDocumentPart;
            if (mainPart == null)
                yield break;

            yield return mainPart;

            if (mainPart.StyleDefinitionsPart != null)
                yield return mainPart.StyleDefinitionsPart;

            if (mainPart.NumberingDefinitionsPart != null)
                yield return mainPart.NumberingDefinitionsPart;

            // headers / footers
            foreach (var hp in mainPart.HeaderParts)
                yield return hp;

            foreach (var fp in mainPart.FooterParts)
                yield return fp;

            // extras, just in case
            if (mainPart.FootnotesPart != null)
                yield return mainPart.FootnotesPart;

            if (mainPart.EndnotesPart != null)
                yield return mainPart.EndnotesPart;

            if (mainPart.WordprocessingCommentsPart != null)
                yield return mainPart.WordprocessingCommentsPart;
        }

        // ------------------------------------------------------------
        // Fix 1: boolean attributes
        //
        //  - OnOffType: normalize 0/1/true/false/on/off -> true/false
        //  - tblHeader / cantSplit: normalize any 0/1/true/false/on/off -> on/off
        //
        //  This is what fixes the validator errors on w:tblHeader and w:cantSplit.
        // ------------------------------------------------------------
        private static void FixNonCompliantBooleans(WordprocessingDocument doc)
        {
            foreach (var part in GetAllRelevantParts(doc).Where(p => p.RootElement != null))
            {
                var root = part.RootElement!;

                // ----------------------------------------------------
                // 1) ST_OnOff / OnOffType -> normalize to true/false
                // ----------------------------------------------------
                foreach (var el in root.Descendants<OnOffType>())
                {
                    if (el.Val == null)
                        continue;

                    var raw = el.Val.InnerText;

                    if (string.IsNullOrEmpty(raw))
                        continue;

                    if (string.Equals(raw, "0", StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(raw, "false", StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(raw, "off", StringComparison.OrdinalIgnoreCase))
                    {
                        el.Val.Value = false;
                    }
                    else if (string.Equals(raw, "1", StringComparison.OrdinalIgnoreCase) ||
                             string.Equals(raw, "true", StringComparison.OrdinalIgnoreCase) ||
                             string.Equals(raw, "on", StringComparison.OrdinalIgnoreCase))
                    {
                        el.Val.Value = true;
                    }
                    // otherwise, leave it alone
                }

                // ----------------------------------------------------
                // 2) OnOffOnlyType elements by name:
                //    - <w:tblHeader>
                //    - <w:cantSplit>
                //
                //    These must serialize as w:val="on" or w:val="off".
                // ----------------------------------------------------
                foreach (var el in root
                    .Descendants()
                    .Where(e =>
                        e.NamespaceUri == WordNs &&
                        (e.LocalName == "tblHeader" || e.LocalName == "cantSplit")))
                {
                    if (!el.HasAttributes)
                        continue;

                    var attrs = el.GetAttributes();
                    foreach (var attr in attrs)
                    {
                        if (attr.LocalName == "val" && attr.NamespaceUri == WordNs)
                        {
                            var raw = attr.Value;
                            if (string.IsNullOrEmpty(raw))
                                continue;

                            bool isOn =
                                string.Equals(raw, "1", StringComparison.OrdinalIgnoreCase) ||
                                string.Equals(raw, "true", StringComparison.OrdinalIgnoreCase) ||
                                string.Equals(raw, "on", StringComparison.OrdinalIgnoreCase);

                            string newLexical = isOn ? "on" : "off";

                            var newAttr = new OpenXmlAttribute(
                                attr.Prefix,
                                attr.LocalName,
                                attr.NamespaceUri,
                                newLexical);

                            el.SetAttribute(newAttr);
                        }
                    }
                }
            }
        }

        // ------------------------------------------------------------
        // Fix 2: integer attributes like w:w="100.0" -> "100"
        // ------------------------------------------------------------
        private static void FixNonCompliantIntegers(WordprocessingDocument doc)
        {
            foreach (var part in GetAllRelevantParts(doc).Where(p => p.RootElement != null))
            {
                var root = part.RootElement!;
                foreach (var el in root.Descendants())
                {
                    if (!el.HasAttributes)
                        continue;

                    var attributesToFix = new List<OpenXmlAttribute>();

                    foreach (var attr in el.GetAttributes())
                    {
                        bool isCandidate =
                            attr.LocalName == "w" ||
                            attr.LocalName == "hanging" ||
                            attr.LocalName == "val";

                        if (!isCandidate || string.IsNullOrEmpty(attr.Value))
                            continue;

                        if (!attr.Value.Contains("."))
                            continue;

                        if (double.TryParse(attr.Value,
                                NumberStyles.Float,
                                CultureInfo.InvariantCulture,
                                out var dVal))
                        {
                            string intVal = ((long)Math.Round(dVal))
                                .ToString(CultureInfo.InvariantCulture);

                            if (!string.Equals(intVal, attr.Value, StringComparison.Ordinal))
                            {
                                attributesToFix.Add(
                                    new OpenXmlAttribute(attr.Prefix, attr.LocalName, attr.NamespaceUri, intVal));
                            }
                        }
                    }

                    foreach (var newAttr in attributesToFix)
                    {
                        el.SetAttribute(newAttr);
                    }
                }
            }
        }

        // ------------------------------------------------------------
        // Fix 3 & 4: w:id for tracked changes *and* tblGridChange
        //
        // We:
        //   1. Scan all w:id values in the main document to find the global max.
        //   2. For all tracked change elements and <w:tblGridChange>, assign
        //      new unique ids strictly above that max.
        //
        // This removes duplicate 0/1 ids the validator complains about
        // while leaving bookmark/comment IDs untouched.
        // ------------------------------------------------------------
        private static void FixTrackedChangeIds(WordprocessingDocument doc)
        {
            var mainPart = doc.MainDocumentPart;
            if (mainPart?.Document?.Body == null)
                return;

            var root = mainPart.Document;

            // 1) Find highest numeric w:id in the document
            int maxId = 0;

            foreach (var el in root.Descendants())
            {
                if (!el.HasAttributes)
                    continue;

                foreach (var attr in el.GetAttributes())
                {
                    if (attr.LocalName == "id" &&
                        attr.NamespaceUri == WordNs &&
                        int.TryParse(attr.Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var id))
                    {
                        if (id > maxId)
                            maxId = id;
                    }
                }
            }

            int nextId = maxId + 1;

            // Elements whose w:id we want to normalize.
            var trackedElementNames = new HashSet<string>(StringComparer.Ordinal)
            {
                "ins",
                "del",
                "moveFrom",
                "moveTo",
                "moveFromRangeStart",
                "moveFromRangeEnd",
                "moveToRangeStart",
                "moveToRangeEnd",
                // This is the one OpenXML was complaining about in your logs:
                "tblGridChange"
            };

            foreach (var el in root.Descendants()
                         .Where(e =>
                             e.NamespaceUri == WordNs &&
                             trackedElementNames.Contains(e.LocalName)))
            {
                var newId = (nextId++).ToString(CultureInfo.InvariantCulture);

                // This will add or replace w:id
                var idAttr = new OpenXmlAttribute("w", "id", WordNs, newId);
                el.SetAttribute(idAttr);
            }
        }
    }
}
