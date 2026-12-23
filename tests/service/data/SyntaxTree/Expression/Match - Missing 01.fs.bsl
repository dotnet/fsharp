ImplFile
  (ParsedImplFileInput
     ("/root/Expression/Match - Missing 01.fs", false, QualifiedNameOfFile M, [],
      [SynModuleOrNamespace
         ([M], false, NamedModule,
          [Let
             (false,
              [SynBinding
                 (None, Normal, false, false, [],
                  PreXmlDoc ((2,0), FSharp.Compiler.Xml.XmlDocCollector),
                  SynValData
                    (None,
                     SynValInfo
                       ([[SynArgInfo ([], false, Some argv)]],
                        SynArgInfo ([], false, None)), None),
                  LongIdent
                    (SynLongIdent ([main], [], [None]), None, None,
                     Pats
                       [Named (SynIdent (argv, None), false, None, (2,9--2,13))],
                     None, (2,4--2,13)), None,
                  Sequential
                    (SuppressNeither, true,
                     Match
                       (Yes (3,4--3,16), Const (Int32 1, (3,10--3,11)),
                        [SynMatchClause
                           (Const (Int32 1, (4,6--4,7)), None,
                            Const (Unit, (4,11--4,13)), (4,6--4,13), Yes,
                            { ArrowRange = Some (4,8--4,10)
                              BarRange = Some (4,4--4,5)
                              WhenKeyword = None });
                         SynMatchClause
                           (Const (Int32 2, (5,6--5,7)), None,
                            Const (Unit, (5,11--5,13)), (5,6--5,13), Yes,
                            { ArrowRange = Some (5,8--5,10)
                              BarRange = Some (5,4--5,5)
                              WhenKeyword = None });
                         SynMatchClause
                           (Const (Int32 3, (6,6--6,7)), None,
                            Const (Unit, (6,11--6,13)), (6,6--6,13), Yes,
                            { ArrowRange = Some (6,8--6,10)
                              BarRange = Some (6,4--6,5)
                              WhenKeyword = None })], (3,4--6,13),
                        { MatchKeyword = (3,4--3,9)
                          WithKeyword = (3,12--3,16) }),
                     Sequential
                       (SuppressNeither, true,
                        ArbitraryAfterError ("match", (8,4--8,9)),
                        Const (Int32 0, (9,4--9,5)), (8,4--9,5),
                        { SeparatorRange = None }), (3,4--9,5),
                     { SeparatorRange = None }), (2,4--2,13), NoneAtLet,
                  { LeadingKeyword = Let (2,0--2,3)
                    InlineKeyword = None
                    EqualsRange = Some (2,14--2,15) })], (2,0--9,5),
              { InKeyword = None });
           NestedModule
             (SynComponentInfo
                ([], None, [], Some (LongIdent (SynLongIdent ([After], [], []))),
                 PreXmlDoc ((11,0), FSharp.Compiler.Xml.XmlDocCollector), false,
                 None, (11,0--11,12)), false,
              [Let
                 (false,
                  [SynBinding
                     (None, Normal, false, false, [],
                      PreXmlDoc ((12,4), FSharp.Compiler.Xml.XmlDocCollector),
                      SynValData
                        (None, SynValInfo ([], SynArgInfo ([], false, None)),
                         None),
                      Named (SynIdent (foo, None), false, None, (12,8--12,11)),
                      None, Const (Int32 1, (12,14--12,15)), (12,8--12,11),
                      Yes (12,4--12,15), { LeadingKeyword = Let (12,4--12,7)
                                           InlineKeyword = None
                                           EqualsRange = Some (12,12--12,13) })],
                  (12,4--12,15), { InKeyword = None })], false, (11,0--12,15),
              { ModuleKeyword = Some (11,0--11,6)
                EqualsRange = Some (11,13--11,14) })],
          PreXmlDoc ((1,0), FSharp.Compiler.Xml.XmlDocCollector), [], None,
          (1,0--12,15), { LeadingKeyword = Module (1,0--1,6) })], (true, true),
      { ConditionalDirectives = []
        WarnDirectives = []
        CodeComments = [] }, set []))

(8,10)-(9,4) parse error Incomplete structured construct at or before this point in expression
