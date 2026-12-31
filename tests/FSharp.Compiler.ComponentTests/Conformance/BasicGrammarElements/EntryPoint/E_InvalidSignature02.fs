// #Regression #NoMT #EntryPoint


// Verify error when signature for the [<EntryPoint>] doesn't
// match expected.



[<EntryPoint>]
let main (args : string[]) =

   printn "Hello, World"

   // Error, must return an int!
   ()
