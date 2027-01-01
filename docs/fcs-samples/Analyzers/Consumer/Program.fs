let first = List.head [ 1; 2 ]
let shouldPrint = if first > 0 then true else false
if shouldPrint then printfn "%d" first
