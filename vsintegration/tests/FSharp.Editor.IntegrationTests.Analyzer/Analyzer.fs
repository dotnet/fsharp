module FSharp.Editor.IntegrationTests.Analyzer

open FSharp.Analyzers

[<AnalyzerExport>]
let register () =
    configured [ "VSI0001" ] (fun project ->
        [ rule "VSI0001" {
              onSyntax (fun (c: Context<ISynConstString>) ->
                  if c.Node.Text = "" then
                      let edits =
                          [
                              { Span = c.Span; NewText = "System.String.Empty" }
                              for file in project.AdditionalFiles do
                                  if not file.Exists then
                                      {
                                          Span =
                                              { c.Span with
                                                  FileName = file.Path
                                                  StartLine = 1
                                                  StartColumn = 0
                                                  EndLine = 1
                                                  EndColumn = 0
                                              }
                                          NewText = "tracked\n"
                                      }
                          ]

                      Diagnostic.create c.Span "Use String.Empty"
                      |> Diagnostic.withFix "Use String.Empty" edits
                      |> c.Emit)
          } ])
