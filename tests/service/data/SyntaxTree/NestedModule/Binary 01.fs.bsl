ImplFile
  (ParsedImplFileInput
     ("/root/NestedModule/Binary 01.fs", false, QualifiedNameOfFile Binary 01,
      [],
      [SynModuleOrNamespace
         ([OutliningTest], false, DeclaredNamespace,
          [NestedModule
             (SynComponentInfo
                ([], None, [], Some (LongIdent (SynLongIdent ([File1], [], []))),
                 PreXmlDoc ((3,0), FSharp.Compiler.Xml.XmlDocCollector), false,
                 None, (3,0--3,12)), false,
              [NestedModule
                 (SynComponentInfo
                    ([], None, [],
                     Some (LongIdent (SynLongIdent ([BeforeModule], [], []))),
                     PreXmlDoc ((5,4), FSharp.Compiler.Xml.XmlDocCollector),
                     false, None, (5,4--5,23)), false,
                  [Let
                     (false,
                      [SynBinding
                         (None, Normal, false, false, [],
                          PreXmlDoc ((6,8), FSharp.Compiler.Xml.XmlDocCollector),
                          SynValData
                            (None, SynValInfo ([], SynArgInfo ([], false, None)),
                             None),
                          Named
                            (SynIdent (foo, None), false, None, (6,12--6,15)),
                          None,
                          Const
                            (String ("bar", Regular, (6,18--6,23)), (6,18--6,23)),
                          (6,12--6,15), Yes (6,8--6,23),
                          { LeadingKeyword = Let (6,8--6,11)
                            InlineKeyword = None
                            EqualsRange = Some (6,16--6,17) })], (6,8--6,23),
                      { InKeyword = None })], false, (5,4--6,23),
                  { ModuleKeyword = Some (5,4--5,10)
                    EqualsRange = Some (5,24--5,25) });
               Types
                 ([SynTypeDefn
                     (SynComponentInfo
                        ([], None, [],
                         Some
                           (LongIdent (SynLongIdent ([BeforeType], [], [None]))),
                         PreXmlDoc ((10,4), FSharp.Compiler.Xml.XmlDocCollector),
                         false, None, (10,9--10,19)),
                      Simple
                        (Union
                           (None,
                            [SynUnionCase
                               ([], SynIdent (Hello, None), Fields [],
                                PreXmlDoc ((11,8), FSharp.Compiler.Xml.XmlDocCollector),
                                None, (11,10--11,15),
                                { BarRange = Some (11,8--11,9)
                                  OfKeyword = None });
                             SynUnionCase
                               ([], SynIdent (World, None),
                                Fields
                                  [SynField
                                     ([], false, None,
                                      LongIdent
                                        (SynLongIdent ([int], [], [None])),
                                      false,
                                      PreXmlDoc ((12,19), FSharp.Compiler.Xml.XmlDocCollector),
                                      None, (12,19--12,22),
                                      { LeadingKeyword = None
                                        MutableKeyword = None })],
                                PreXmlDoc ((12,8), FSharp.Compiler.Xml.XmlDocCollector),
                                None, (12,10--12,22),
                                { BarRange = Some (12,8--12,9)
                                  OfKeyword = Some (12,16--12,18) })],
                            (11,8--12,22)), (11,8--12,22)), [], None,
                      (10,9--12,22), { LeadingKeyword = Type (10,4--10,8)
                                       EqualsRange = Some (10,20--10,21)
                                       WithKeyword = None })], (10,4--12,22));
               Expr
                 (App
                    (NonAtomic, false,
                     App
                       (NonAtomic, true,
                        LongIdent
                          (false,
                           SynLongIdent
                             ([op_PipeRight], [], [Some (OriginalNotation "|>")]),
                           None, (14,16--14,18)),
                        ArrayOrListComputed
                          (false,
                           Sequential
                             (SuppressNeither, true,
                              Const (Int32 1, (14,9--14,10)),
                              Sequential
                                (SuppressNeither, true,
                                 Const (Int32 2, (14,11--14,12)),
                                 Const (Int32 3, (14,13--14,14)), (14,11--14,14),
                                 { SeparatorRange = Some (14,12--14,13) }),
                              (14,9--14,14),
                              { SeparatorRange = Some (14,10--14,11) }),
                           (14,8--14,15)), (14,8--14,18)),
                     ArbitraryAfterError ("declExprInfixBarOp2", (14,18--14,18)),
                     (14,8--14,18)), (14,8--14,18));
               NestedModule
                 (SynComponentInfo
                    ([], None, [],
                     Some (LongIdent (SynLongIdent ([AfterModule], [], []))),
                     PreXmlDoc ((17,4), FSharp.Compiler.Xml.XmlDocCollector),
                     false, None, (17,4--17,22)), false,
                  [Let
                     (false,
                      [SynBinding
                         (None, Normal, false, false, [],
                          PreXmlDoc ((18,8), FSharp.Compiler.Xml.XmlDocCollector),
                          SynValData
                            (None, SynValInfo ([], SynArgInfo ([], false, None)),
                             None),
                          Named
                            (SynIdent (foo, None), false, None, (18,12--18,15)),
                          None,
                          Const
                            (String ("bar", Regular, (18,18--18,23)),
                             (18,18--18,23)), (18,12--18,15), Yes (18,8--18,23),
                          { LeadingKeyword = Let (18,8--18,11)
                            InlineKeyword = None
                            EqualsRange = Some (18,16--18,17) })], (18,8--18,23),
                      { InKeyword = None })], false, (17,4--18,23),
                  { ModuleKeyword = Some (17,4--17,10)
                    EqualsRange = Some (17,23--17,24) });
               Types
                 ([SynTypeDefn
                     (SynComponentInfo
                        ([], None, [],
                         Some
                           (LongIdent (SynLongIdent ([AfterType], [], [None]))),
                         PreXmlDoc ((22,4), FSharp.Compiler.Xml.XmlDocCollector),
                         false, None, (22,9--22,18)),
                      Simple
                        (Union
                           (None,
                            [SynUnionCase
                               ([], SynIdent (Hello, None), Fields [],
                                PreXmlDoc ((23,8), FSharp.Compiler.Xml.XmlDocCollector),
                                None, (23,10--23,15),
                                { BarRange = Some (23,8--23,9)
                                  OfKeyword = None });
                             SynUnionCase
                               ([], SynIdent (World, None),
                                Fields
                                  [SynField
                                     ([], false, None,
                                      LongIdent
                                        (SynLongIdent ([int], [], [None])),
                                      false,
                                      PreXmlDoc ((24,19), FSharp.Compiler.Xml.XmlDocCollector),
                                      None, (24,19--24,22),
                                      { LeadingKeyword = None
                                        MutableKeyword = None })],
                                PreXmlDoc ((24,8), FSharp.Compiler.Xml.XmlDocCollector),
                                None, (24,10--24,22),
                                { BarRange = Some (24,8--24,9)
                                  OfKeyword = Some (24,16--24,18) })],
                            (23,8--24,22)), (23,8--24,22)), [], None,
                      (22,9--24,22), { LeadingKeyword = Type (22,4--22,8)
                                       EqualsRange = Some (22,19--22,20)
                                       WithKeyword = None })], (22,4--24,22))],
              false, (3,0--24,22), { ModuleKeyword = Some (3,0--3,6)
                                     EqualsRange = Some (3,13--3,14) })],
          PreXmlDocEmpty, [], None, (1,0--24,22),
          { LeadingKeyword = Namespace (1,0--1,9) })], (true, true),
      { ConditionalDirectives = []
        WarnDirectives = []
        CodeComments =
         [LineComment (8,4--8,13); LineComment (9,4--9,14);
          LineComment (20,4--20,12); LineComment (21,4--21,14)] }, set []))

(14,8)-(14,9) parse error Unexpected expression in type definition. Expressions must be at module level or inside a member or binding.
(14,16)-(14,18) parse error Unexpected token '|>' or incomplete expression
