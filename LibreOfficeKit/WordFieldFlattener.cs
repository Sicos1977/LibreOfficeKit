using System.Text;
using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Wordprocessing;

namespace LibreOfficeKit;

/// <summary>
///     Flattens supported fields in a DOCX file by replacing them with their cached results, while preserving dynamic page-number fields.
/// </summary>
internal static class WordFieldFlattener
{
    #region Private class Field
    private sealed class Field
    {
        /// <summary>
        ///     The accumulated field instruction.
        /// </summary>
        public StringBuilder Instruction { get; } = new();

        /// <summary>
        ///     Whether the field has a cached-result separator.
        /// </summary>
        public bool HasSeparator { get; set; }

        /// <summary>
        ///     Whether the field should be replaced by its cached result.
        /// </summary>
        public bool FlattenField { get; set; }
    }
    #endregion

    #region Flatten
    /// <summary>
    ///     Flattens supported fields in a DOCX file.
    /// </summary>
    /// <param name="fileName">The path to the DOCX file to flatten.</param>
    internal static void Flatten(string fileName)
    {
        using var document = WordprocessingDocument.Open(fileName, true);
        
        var main = document.MainDocumentPart ?? throw new InvalidDataException("The Word document has no main document part.");
        
        if (main.Document?.Body == null) 
            throw new InvalidDataException("The Word document has no body.");

        List<OpenXmlPartRootElement> roots =
        [
            main.Document,
            .. main.HeaderParts.Select(p => p.Header).Where(p => p != null)!,
            .. main.FooterParts.Select(p => p.Footer).Where(p => p != null)!
        ];
        if (main.FootnotesPart?.Footnotes is { } footnotes) roots.Add(footnotes);
        if (main.EndnotesPart?.Endnotes is { } endnotes) roots.Add(endnotes);

        foreach (var root in roots)
        {
            FlattenRoot(root);
            root.Save();
        }
    }
    #endregion

    #region FlattenRoot
    /// <summary>
    ///     Replaces fields in a document story with their cached results.
    /// </summary>
    /// <param name="root">The root element of the document story to flatten.</param>
    private static void FlattenRoot(OpenXmlPartRootElement root)
    {
        var elements = root.Descendants().ToList();
        var fields = new Dictionary<FieldChar, Field>();
        var stack = new Stack<Field>();

        foreach (var element in elements)
        {
            switch (element)
            {
                case FieldChar marker:
                {
                    var type = marker.FieldCharType?.Value;
                    if (type == FieldCharValues.Begin)
                    {
                        var field = new Field();
                        stack.Push(field);
                        fields.Add(marker, field);
                    }
                    else if (type == FieldCharValues.Separate)
                    {
                        if (stack.Count == 0 || stack.Peek().HasSeparator)
                            throw new InvalidDataException("Invalid Word field separator.");
                        stack.Peek().HasSeparator = true;
                    }
                    else if (type == FieldCharValues.End)
                    {
                        if (stack.Count == 0) throw new InvalidDataException("Invalid Word field end.");
                        var completed = stack.Pop();
                        completed.FlattenField = !IsPageField(completed.Instruction.ToString());
                        if (completed is { FlattenField: true, HasSeparator: false })
                            throw new InvalidDataException("Word field has no cached result.");
                    }
                    else
                        throw new InvalidDataException("Unknown Word field marker.");

                    break;
                }
                case FieldCode code when stack.Count > 0 && !stack.Peek().HasSeparator:
                    stack.Peek().Instruction.Append(code.Text);
                    break;
            }
        }

        if (stack.Count != 0) throw new InvalidDataException("Unclosed Word field.");

        var active = new Stack<(Field Field, bool InResult)>();
        var remove = new List<OpenXmlElement>();

        foreach (var element in elements)
        {
            if (element.Ancestors<FieldChar>().Any() || element.Ancestors<RunProperties>().Any()) continue;
            if (element.Ancestors<SimpleField>().Any(remove.Contains)) continue;
            var hidden = active.Any(f => f.Field.FlattenField && !f.InResult);
            if (element is FieldChar marker)
            {
                var type = marker.FieldCharType?.Value;
                if (type == FieldCharValues.Begin)
                {
                    var field = fields[marker];
                    if (hidden || field.FlattenField) remove.Add(marker);
                    active.Push((field, false));
                }
                else if (type == FieldCharValues.Separate)
                {
                    var before = active.Pop();
                    if (hidden || before.Field.FlattenField) remove.Add(marker);
                    active.Push((before.Field, true));
                }
                else if (type == FieldCharValues.End)
                {
                    var ending = active.Pop();
                    if (hidden || ending.Field.FlattenField) remove.Add(marker);
                }
            }
            else if (hidden && (element is SimpleField || (!element.HasChildren && element is not RunProperties)))
                remove.Add(element);
        }

        foreach (var element in remove) element.Remove();

        foreach (var simple in root.Descendants<SimpleField>().Reverse().ToList().Where(simple => !IsPageField(simple.Instruction?.Value ?? string.Empty)))
        {
            if (!simple.HasChildren) throw new InvalidDataException("Word field has no cached result.");
            foreach (var child in simple.ChildElements.ToList())
            {
                child.Remove();
                simple.Parent!.InsertBefore(child, simple);
            }
            simple.Remove();
        }
    }
    #endregion

    #region IsPageField
    /// <summary>
    ///     Determines whether an instruction represents a dynamic page-number field.
    /// </summary>
    /// <param name="instruction">The field instruction to evaluate.</param>
    /// <returns><c>true</c> if the instruction represents a dynamic page-number field; otherwise, <c>false</c>.</returns>
    internal static bool IsPageField(string instruction)
    {
        var value = instruction.TrimStart();
        var length = 0;
        while (length < value.Length && char.IsLetter(value[length])) length++;
        var name = value.Substring(0, length);
        return name.Equals("PAGE", StringComparison.OrdinalIgnoreCase) ||
               name.Equals("NUMPAGES", StringComparison.OrdinalIgnoreCase) ||
               name.Equals("SECTIONPAGES", StringComparison.OrdinalIgnoreCase);
    }
    #endregion
}