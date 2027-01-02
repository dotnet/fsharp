/// Turns the checker's descriptions of symbols into Markdown.
module internal FSharp.Compiler.LanguageServer.Common.Descriptions

open System
open System.IO
open System.Text.RegularExpressions
open System.Xml
open System.Xml.Linq

open FSharp.Compiler.EditorServices
open FSharp.Compiler.Symbols
open FSharp.Compiler.Xml

let private whiteSpace = Regex(@"\s+", RegexOptions.CultureInvariant)

/// Guards the cache of documentation files, which XmlDocumentationInfo keeps for the whole process.
let private documentationFiles = obj ()

let private tryDocument (xmlDoc: FSharpXmlDoc) =
    let text =
        match xmlDoc with
        | FSharpXmlDoc.None -> None
        | FSharpXmlDoc.FromXmlText doc -> Some(doc.GetXmlText())
        | FSharpXmlDoc.FromXmlFile(assembly, signature) ->
            lock documentationFiles (fun () ->
                XmlDocumentationInfo.TryCreateFromFile(Path.ChangeExtension(assembly, ".xml"))
                |> Option.bind _.TryGetXmlDocBySig(signature)
                |> Option.map _.GetXmlText())

    match text with
    | Some text ->
        try
            ValueSome(XElement.Parse($"<doc>{text}</doc>", LoadOptions.PreserveWhitespace))
        with :? XmlException ->
            ValueNone
    | None -> ValueNone

let rec private render (node: XNode) =
    match node with
    | :? XText as text -> whiteSpace.Replace(text.Value, " ")
    | :? XElement as element ->
        match element.Name.LocalName with
        | "c" -> $"`{element.Value}`"
        | "code" -> $"\n\n```fsharp\n{element.Value.Trim()}\n```\n\n"
        | "para" -> $"\n\n{renderContent element}\n\n"
        | "see"
        | "seealso"
        | "paramref"
        | "typeparamref" when element.IsEmpty ->
            match element.Attributes() |> Seq.tryHead with
            // The value of a cref starts with the kind of the symbol, such as "T:".
            | Some target -> $"`{target.Value.Substring(target.Value.IndexOf(':') + 1)}`"
            | None -> ""
        | _ -> renderContent element
    | _ -> ""

and private renderContent (element: XElement) =
    element.Nodes() |> Seq.map render |> String.concat ""

let private section (name: string) isWanted xmlDoc =
    match tryDocument xmlDoc with
    | ValueSome document ->
        document.Elements(XName.Get name)
        |> Seq.filter isWanted
        |> Seq.map (fun element -> (renderContent element).Trim())
        |> String.concat "\n\n"
    | ValueNone -> ""

let summary xmlDoc =
    section "summary" (fun _ -> true) xmlDoc

let parameter (name: string) xmlDoc =
    let isNamed (element: XElement) =
        match element.Attribute(XName.Get "name") with
        | null -> false
        | attribute -> String.Equals(attribute.Value, name, StringComparison.Ordinal)

    section "param" isNamed xmlDoc

/// The signatures and the summary of what a name stands for. Empty when the checker has nothing to say.
let toolTip (ToolTipText elements) =
    let paragraphs =
        seq {
            for element in elements do
                match element with
                | ToolTipElement.Group(first :: _ as overloads) ->
                    let signatures = overloads |> Seq.map _.MainDescription.Text |> String.concat "\n"
                    $"```fsharp\n{signatures}\n```"
                    summary first.XmlDoc
                    first.TypeMapping |> Seq.map _.Text |> String.concat "\n\n"
                | _ -> ()
        }

    paragraphs
    |> Seq.filter (String.IsNullOrWhiteSpace >> not)
    |> String.concat "\n\n"
