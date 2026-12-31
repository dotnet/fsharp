// A tuple type outside CoreLib that does not implement ITuple, reached only through FSharpType.MakeTupleType(assembly, ...).
// Compiled last, so no other test file resolves System.Tuple<_, _> to it.
namespace System

type Tuple<'T1, 'T2>(item1: 'T1, item2: 'T2) =
    member _.Item1 = item1
    member _.Item2 = item2
