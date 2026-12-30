// #Conformance #FSI
module FlagCheck
#nowarn "22"
#if INTERACTIVE
printn "INTERACTIVE is defined"
#endif
#if COMPILED
printn "COMPILED is defined"
#endif
