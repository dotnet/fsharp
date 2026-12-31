// Copyright (c) Microsoft Corporation. All Rights Reserved. See License.txt in the project root for license information.

module internal FSharp.Compiler.AnalyzerTree

open FSharp.Analyzers
open FSharp.Compiler.Text

let span (m: range) =
    {
        FileName = m.FileName
        StartLine = m.StartLine
        StartColumn = m.StartColumn
        EndLine = m.EndLine
        EndColumn = m.EndColumn
    }

let range (span: SourceSpan) =
    Range.mkRange span.FileName (Position.mkPos span.StartLine span.StartColumn) (Position.mkPos span.EndLine span.EndColumn)

let orderBySource (items: ResizeArray<'T>) (rangeOf: 'T -> range) =
    let mutable ordered = true
    let mutable index = 1

    while ordered && index < items.Count do
        ordered <- not (Position.posGt (rangeOf items[index - 1]).Start (rangeOf items[index]).Start)
        index <- index + 1

    if not ordered then
        let keys =
            Array.init items.Count (fun index ->
                let m = rangeOf items[index]
                struct (m.StartLine, m.StartColumn, index))

        let snapshot = items.ToArray()
        System.Array.Sort(keys, snapshot)
        items.Clear()
        items.AddRange snapshot

[<Sealed>]
type Source(fileName: string, text: Lazy<ISourceText>) =
    let contents =
        lazy
            (let source = text.Value
             source.GetSubTextString(0, source.Length))

    let lineStarts =
        lazy
            [|
                let source = contents.Value
                yield 0

                for i in 0 .. source.Length - 1 do
                    if source[i] = '\n' then
                        yield i + 1
            |]

    let contentHash =
        lazy
            (use hash = System.Security.Cryptography.SHA256.Create()
             System.Convert.ToBase64String(hash.ComputeHash(System.Text.Encoding.UTF8.GetBytes contents.Value)))

    let lineBounds line =
        let starts = lineStarts.Value
        let start = starts[line - 1]

        let finish =
            if line < starts.Length then
                starts[line] - 1
            else
                contents.Value.Length

        struct (start, finish)

    let tryOffset (p: pos) =
        if p.Line < 1 || p.Line > lineStarts.Value.Length || p.Column < 0 then
            ValueNone
        else
            let struct (start, finish) = lineBounds p.Line

            if p.Column > finish - start then
                ValueNone
            else
                ValueSome(start + p.Column)

    member _.FileName = fileName
    member val File = SourceFile(fileName, contents)
    member _.ContentHash = contentHash.Value

    member _.TryOffsets(start, finish) =
        match tryOffset start, tryOffset finish with
        | ValueSome start, ValueSome finish when finish >= start -> ValueSome(struct (start, finish))
        | _ -> ValueNone

    member this.TryText(m: range) =
        if m.FileName <> fileName then
            ValueNone
        else
            match this.TryOffsets(m.Start, m.End) with
            | ValueSome(struct (start, finish)) -> ValueSome(contents.Value.Substring(start, finish - start))
            | ValueNone -> ValueNone

    member _.Text(m: range) =
        let offset (p: pos) =
            if p.Line < 1 || p.Line > lineStarts.Value.Length then
                -1
            else
                min contents.Value.Length (lineStarts.Value[p.Line - 1] + p.Column)

        let start, finish = offset m.Start, offset m.End

        if m.FileName <> fileName || start < 0 || finish < start then
            ""
        else
            contents.Value.Substring(start, finish - start)

    member this.Token(m: range) =
        {
            Text = this.Text m
            Span = span m
            Trivia = None
        }

    member _.Line(line: int) =
        if line < 1 || line > lineStarts.Value.Length then
            ""
        else
            let struct (start, finish) = lineBounds line
            contents.Value.Substring(start, finish - start).TrimEnd '\r'
