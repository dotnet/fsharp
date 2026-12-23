module Concurrent4

let erasedBefore = BasicProvider.ErasedProvider<4>.Count
type Concurrent4 = BasicProvider.GenerativeProvider<4>
let erasedAfter = BasicProvider.ErasedProvider<104>.Count
