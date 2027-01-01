Cases.fs(16,21-16,36): Info PURE001: Call to 'PureCases.writesGlobal' inside 'PureCases.callsImpure' is not known to be pure.
Cases.fs(18,27-18,45): Info PURE001: Call to 'PureCases.externalUnknown' inside 'PureCases.transitiveUnknown' is not known to be pure.
CasesZ.fs(17,4-17,23): Info PURE001: Call to 'ConsumerProjectRef.useLibraryImpure' inside 'ConsumerProjectRef.main' is not known to be pure.
CasesZ.fs(18,12-18,36): Info PURE001: Call to 'ConsumerProjectRef.useFoundational' inside 'ConsumerProjectRef.main' is not known to be pure.
Cases.fs(10,4-10,12): Info PURE002: Function 'PureCases.localRef' is not transitively pure.
Cases.fs(15,4-15,16): Info PURE002: Function 'PureCases.writesGlobal' is not transitively pure.
Cases.fs(16,4-16,15): Info PURE002: Function 'PureCases.callsImpure' is not transitively pure.
Cases.fs(17,4-17,19): Info PURE002: Function 'PureCases.externalUnknown' is not transitively pure.
Cases.fs(18,4-18,21): Info PURE002: Function 'PureCases.transitiveUnknown' is not transitively pure.
Cases.fs(20,4-20,15): Info PURE002: Function 'PureCases.higherOrder' is not transitively pure.
Cases.fs(21,4-21,10): Info PURE002: Function 'PureCases.quoted' is not transitively pure.
CasesZ.fs(9,4-9,20): Info PURE002: Function 'ConsumerProjectRef.useLibraryImpure' is not transitively pure.
CasesZ.fs(12,4-12,19): Info PURE002: Function 'ConsumerProjectRef.useFoundational' is not transitively pure.
CasesZ.fs(15,4-15,8): Info PURE002: Function 'ConsumerProjectRef.main' is not transitively pure.
Cases.fs(4,4-4,14): Info PURE003: Function 'PureCases.arithmetic' is transitively pure.
Cases.fs(5,4-5,12): Info PURE003: Function 'PureCases.constant' is transitively pure.
Cases.fs(6,4-6,16): Info PURE003: Function 'PureCases.localMutable' is transitively pure.
Cases.fs(19,8-19,17): Info PURE003: Function 'PureCases.recursive' is transitively pure.
CasesZ.fs(6,4-6,18): Info PURE003: Function 'ConsumerProjectRef.useLibraryPure' is transitively pure.
