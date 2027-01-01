module Concurrent7

let erasedBefore = BasicProvider.ErasedProvider<7>.Count
type Concurrent7 = BasicProvider.GenerativeProvider<7>
let erasedAfter = BasicProvider.ErasedProvider<107>.Count
