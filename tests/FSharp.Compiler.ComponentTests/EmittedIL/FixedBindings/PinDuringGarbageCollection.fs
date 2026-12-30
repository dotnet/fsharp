module FixedExpressions
open Microsoft.FSharp.NativeInterop
open System

// If the pinned address is reported to the GC as an object, a collection takes what it points at for a method table and
// the process dies. The value must have its lowest bit clear, or the GC takes the "object" for one it has already marked.
// Optimized code need not keep the address in a stack slot, so this must be compiled with --optimize- and debug info: only
// then is the assembly marked for the JIT not to optimize it.
type Holder() =
    let mutable value = 0x7878
    member _.GetPinnableReference () : byref<int> = &value

let pinString (text: string) =
    use ptr = fixed text
    GC.Collect()
    NativePtr.read ptr

let pinObject (holder: Holder) =
    use ptr = fixed holder
    GC.Collect()
    NativePtr.read ptr

[<EntryPoint>]
let main _ =
    if pinString (String('x', 40)) = 'x' && pinObject (Holder()) = 0x7878 then
        0
    else
        failwith "Test failed - the pinned value changed"
