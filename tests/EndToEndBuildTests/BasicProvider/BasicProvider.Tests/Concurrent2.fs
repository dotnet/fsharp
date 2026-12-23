module Concurrent2

let erasedBefore = BasicProvider.ErasedProvider<2>.Count
type Concurrent2 = BasicProvider.GenerativeProvider<2>
let erasedAfter = BasicProvider.ErasedProvider<102>.Count
