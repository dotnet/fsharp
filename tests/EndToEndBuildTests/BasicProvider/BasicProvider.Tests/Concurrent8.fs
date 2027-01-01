module Concurrent8

let erasedBefore = BasicProvider.ErasedProvider<8>.Count
type Concurrent8 = BasicProvider.GenerativeProvider<8>
let erasedAfter = BasicProvider.ErasedProvider<108>.Count
