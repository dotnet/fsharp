Cases.fs(6,8-6,16): Warning IONIDE-011: `a = null` is suboptimal, use `isNull a` instead.
  fix Use isNull: (6,8-6,16) a = null -> isNull a
Cases.fs(11,8-11,16): Warning IONIDE-011: `a = null` is suboptimal, use `isNull a` instead.
  fix Use isNull: (11,8-11,16) null = a -> isNull a
Cases.fs(16,4-16,15): Warning IONIDE-011: `a = null` is suboptimal, use `isNull a` instead.
  fix Use isNull: (16,4-16,15) a () = null -> isNull (a ())
Cases.fs(21,4-21,16): Warning IONIDE-011: `a = null` is suboptimal, use `isNull a` instead.
  fix Use isNull: (21,4-21,16) "meh" = null -> isNull "meh"
Cases.fs(27,8-27,17): Warning IONIDE-011: a <> null is suboptimal, use `not (isNull a)` instead.
  fix Use isNull: (27,8-27,17) a <> null -> not (isNull a)
Cases.fs(32,8-32,17): Warning IONIDE-011: a <> null is suboptimal, use `not (isNull a)` instead.
  fix Use isNull: (32,8-32,17) null <> a -> not (isNull a)
Cases.fs(37,4-37,16): Warning IONIDE-011: a <> null is suboptimal, use `not (isNull a)` instead.
  fix Use isNull: (37,4-37,16) a () <> null -> not (isNull (a ()))
Cases.fs(42,4-42,17): Warning IONIDE-011: a <> null is suboptimal, use `not (isNull a)` instead.
  fix Use isNull: (42,4-42,17) "meh" <> null -> not (isNull "meh")
