Cases.fs(7,8-7,31): Warning GRA-VIRTUALCALL-001: Consider replacing the call of Seq.averageBy with a function from the List module to avoid the costs of virtual calls.
  fix Use the collection module: (7,8-7,11) Seq -> List
Cases.fs(13,8-13,26): Warning GRA-VIRTUALCALL-001: Consider replacing the call of Seq.average with a function from the List module to avoid the costs of virtual calls.
  fix Use the collection module: (13,8-13,11) Seq -> List
Cases.fs(19,8-19,30): Warning GRA-VIRTUALCALL-001: Consider replacing the call of Seq.contains with a function from the Array module to avoid the costs of virtual calls.
  fix Use the collection module: (19,8-19,11) Seq -> Array
Cases.fs(25,8-25,29): Warning GRA-VIRTUALCALL-001: Consider replacing the call of Seq.contains with a function from the List module to avoid the costs of virtual calls.
  fix Use the collection module: (25,8-25,11) Seq -> List
Cases.fs(31,8-31,28): Warning GRA-VIRTUALCALL-001: Consider replacing the call of Seq.contains with a function from the Set module to avoid the costs of virtual calls.
  fix Use the collection module: (31,8-31,11) Seq -> Set
Cases.fs(43,8-43,23): Warning GRA-VIRTUALCALL-001: Consider replacing the call of Seq.length with a function from the Array module to avoid the costs of virtual calls.
  fix Use the collection module: (43,8-43,11) Seq -> Array
Cases.fs(55,8-55,23): Warning GRA-VIRTUALCALL-001: Consider replacing the call of Seq.length with a function from the List module to avoid the costs of virtual calls.
  fix Use the collection module: (55,8-55,11) Seq -> List
Cases.fs(67,8-67,23): Warning GRA-VIRTUALCALL-001: Consider replacing the call of Seq.length with a function from the Set module to avoid the costs of virtual calls.
  fix Use the collection module: (67,8-67,18) Seq.length -> Set.count
Cases.fs(73,8-73,28): Warning GRA-VIRTUALCALL-001: Consider replacing the call of Seq.fold with a function from the Set module to avoid the costs of virtual calls.
  fix Use the collection module: (73,8-73,11) Seq -> Set
Cases.fs(79,8-79,24): Warning GRA-VIRTUALCALL-001: Consider replacing the call of Seq.length with a function from the Set module to avoid the costs of virtual calls.
  fix Use the collection module: (79,8-79,18) Seq.length -> Set.count
Cases.fs(85,8-85,21): Warning GRA-VIRTUALCALL-001: Consider replacing the call of Seq.max with a function from the Set module to avoid the costs of virtual calls.
  fix Use the collection module: (85,8-85,15) Seq.max -> Set.maxElement
Cases.fs(91,17-91,24): Warning GRA-VIRTUALCALL-001: Consider replacing the call of Seq.min with a function from the Set module to avoid the costs of virtual calls.
  fix Use the collection module: (91,17-91,24) Seq.min -> Set.minElement
