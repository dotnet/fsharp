module Concurrent3

let erasedBefore = BasicProvider.ErasedProvider<3>.Count
type Concurrent3 = BasicProvider.GenerativeProvider<3>
let erasedAfter = BasicProvider.ErasedProvider<103>.Count
