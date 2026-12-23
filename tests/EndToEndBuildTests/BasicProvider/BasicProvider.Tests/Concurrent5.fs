module Concurrent5

let erasedBefore = BasicProvider.ErasedProvider<5>.Count
type Concurrent5 = BasicProvider.GenerativeProvider<5>
let erasedAfter = BasicProvider.ErasedProvider<105>.Count
