module Concurrent1

let erasedBefore = BasicProvider.ErasedProvider<1>.Count
type Concurrent1 = BasicProvider.GenerativeProvider<1>
let erasedAfter = BasicProvider.ErasedProvider<101>.Count
