ImplFile
  (ParsedImplFileInput
     ("/root/Type/Union 09.fs", false, QualifiedNameOfFile M, [],
      [SynModuleOrNamespace
         ([M], false, NamedModule,
          [Types
             ([SynTypeDefn
                 (SynComponentInfo
                    ([], None, [],
                     Some (LongIdent (SynLongIdent ([U], [], [None]))),
                     PreXmlDoc ((3,0), FSharp.Compiler.Xml.XmlDocCollector),
                     false, None, (3,5--3,6)),
                  Simple
                    (Union
                       (None,
                        [SynUnionCase
                           ([], SynIdent (A, None), Fields [],
                            PreXmlDoc ((4,0), FSharp.Compiler.Xml.XmlDocCollector),
                            None, (4,2--4,3), { BarRange = Some (4,0--4,1)
                                                OfKeyword = None });
                         SynUnionCase
                           ([], SynIdent (B, None), Fields [],
                            PreXmlDoc ((5,0), FSharp.Compiler.Xml.XmlDocCollector),
                            None, (5,2--5,3), { BarRange = Some (5,0--5,1)
                                                OfKeyword = None })], (4,0--5,3)),
                     (4,0--5,3)), [], None, (3,5--5,3),
                  { LeadingKeyword = Type (3,0--3,4)
                    EqualsRange = Some (3,7--3,8)
                    WithKeyword = None })], (3,0--5,3));
           Expr
             (App
                (NonAtomic, false,
                 App
                   (NonAtomic, true,
                    LongIdent
                      (false,
                       SynLongIdent
                         ([op_PipeRight], [], [Some (OriginalNotation "|>")]),
                       None, (6,4--6,6)),
                    ArrayOrListComputed
                      (false, Const (Int32 1, (6,1--6,2)), (6,0--6,3)),
                    (6,0--6,6)), Ident ignore, (6,0--6,13)), (6,0--6,13));
           Types
             ([SynTypeDefn
                 (SynComponentInfo
                    ([], None, [],
                     Some (LongIdent (SynLongIdent ([V], [], [None]))),
                     PreXmlDoc ((8,0), FSharp.Compiler.Xml.XmlDocCollector),
                     false, None, (8,5--8,6)),
                  Simple
                    (Union
                       (None,
                        [SynUnionCase
                           ([], SynIdent (C, None), Fields [],
                            PreXmlDoc ((9,4), FSharp.Compiler.Xml.XmlDocCollector),
                            None, (9,6--9,7), { BarRange = Some (9,4--9,5)
                                                OfKeyword = None });
                         SynUnionCase
                           ([{ Attributes =
                                [{ TypeName =
                                    SynLongIdent ([Obsolete], [], [None])
                                   ArgExpr = Const (Unit, (10,8--10,16))
                                   Target = None
                                   AppliesToGetterAndSetter = false
                                   Range = (10,8--10,16) }]
                               Range = (10,6--10,18) }], SynIdent (D, None),
                            Fields [],
                            PreXmlDoc ((10,4), FSharp.Compiler.Xml.XmlDocCollector),
                            None, (10,6--10,20), { BarRange = Some (10,4--10,5)
                                                   OfKeyword = None })],
                        (9,4--10,20)), (9,4--10,20)), [], None, (8,5--10,20),
                  { LeadingKeyword = Type (8,0--8,4)
                    EqualsRange = Some (8,7--8,8)
                    WithKeyword = None })], (8,0--10,20));
           Expr
             (Match
                (Yes (12,0--12,12), Const (Int32 1, (12,6--12,7)),
                 [SynMatchClause
                    (Wild (13,2--13,3), None, Const (Unit, (13,7--13,9)),
                     (13,2--13,9), Yes, { ArrowRange = Some (13,4--13,6)
                                          BarRange = Some (13,0--13,1)
                                          WhenKeyword = None })], (12,0--13,9),
                 { MatchKeyword = (12,0--12,5)
                   WithKeyword = (12,8--12,12) }), (12,0--13,9))],
          PreXmlDoc ((1,0), FSharp.Compiler.Xml.XmlDocCollector), [], None,
          (1,0--13,9), { LeadingKeyword = Module (1,0--1,6) })], (true, true),
      { ConditionalDirectives = []
        WarnDirectives = []
        CodeComments = [] }, set []))
