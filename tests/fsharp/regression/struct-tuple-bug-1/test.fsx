// #Regression 
let failures = ref false
let report_failure msg = 
  printfn "%A" msg
  failures := true

try
    let struct (_x,_y) = struct (1,2)
    ()
with ex -> report_failure (ex.ToString())

let _ =
    if !failures then 
        printn "Test Failed"
        exit 1
    else
        print "TEST PASSED OK" 
        print "TEST PASSED OK" ;
        exit 0
()