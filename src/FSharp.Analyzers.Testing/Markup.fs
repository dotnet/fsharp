// Copyright (c) Microsoft Corporation. All Rights Reserved. See License.txt in the project root for license information.

module internal FSharp.Analyzers.Testing.Markup

open System
open System.Text.RegularExpressions

open FSharp.Analyzers

let private tag = Regex(@"\{\|([A-Za-z][A-Za-z0-9_. -]*):([\s\S]*?)\|\}")
let private compilerId = Regex(@"\AFS[0-9]{4}\z")
let private newline = Regex(@"\r\n|\r|\n")

let strip isKnownId file (source: string) =
    let marks = ResizeArray<_>()
    let mutable removed = 0

    let text =
        tag.Replace(
            source,
            fun m ->
                let id = m.Groups[1].Value

                if compilerId.IsMatch id || isKnownId id then
                    let body = m.Groups[2].Value
                    let start = m.Index - removed
                    marks.Add(id, start, start + body.Length)
                    removed <- removed + m.Length - body.Length
                    body
                else
                    m.Value
        )

    text,
    [
        if marks.Count > 0 then
            let starts = [| yield 0; for m in newline.Matches text -> m.Index + m.Length |]

            let position offset =
                let index = Array.BinarySearch(starts, offset)
                let line = if index < 0 then (~~~index) - 1 else index
                line + 1, offset - starts[line]

            for id, first, last in marks do
                let startLine, startColumn = position first
                let endLine, endColumn = position last

                yield
                    id,
                    {
                        FileName = file
                        StartLine = startLine
                        StartColumn = startColumn
                        EndLine = endLine
                        EndColumn = endColumn
                    }
    ]
