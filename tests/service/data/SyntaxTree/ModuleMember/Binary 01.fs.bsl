ImplFile
  (ParsedImplFileInput
     ("/root/ModuleMember/Binary 01.fs", false, QualifiedNameOfFile M, [],
      [SynModuleOrNamespace
         ([M], false, NamedModule,
          [Expr
             (App
                (NonAtomic, false,
                 App
                   (NonAtomic, true,
                    LongIdent
                      (false,
                       SynLongIdent
                         ([op_PipeRight], [], [Some (OriginalNotation "|>")]),
                       None, (3,4--3,6)),
                    ArrayOrListComputed
                      (false, Const (Int32 1, (3,1--3,2)), (3,0--3,3)),
                    (3,0--3,6)),
                 ArbitraryAfterError ("declExprInfixBarOp2", (3,6--3,6)),
                 (3,0--3,6)), (3,0--3,6));
           NestedModule
             (SynComponentInfo
                ([], None, [], Some (LongIdent (SynLongIdent ([After], [], []))),
                 PreXmlDoc ((5,0), FSharp.Compiler.Xml.XmlDocCollector), false,
                 None, (5,0--5,12)), false,
              [Let
                 (false,
                  [SynBinding
                     (None, Normal, false, false, [],
                      PreXmlDoc ((6,4), FSharp.Compiler.Xml.XmlDocCollector),
                      SynValData
                        (None, SynValInfo ([], SynArgInfo ([], false, None)),
                         None),
                      Named (SynIdent (foo, None), false, None, (6,8--6,11)),
                      None, Const (Int32 1, (6,14--6,15)), (6,8--6,11),
                      Yes (6,4--6,15), { LeadingKeyword = Let (6,4--6,7)
                                         InlineKeyword = None
                                         EqualsRange = Some (6,12--6,13) })],
                  (6,4--6,15), { InKeyword = None })], false, (5,0--6,15),
              { ModuleKeyword = Some (5,0--5,6)
                EqualsRange = Some (5,13--5,14) });
           Types
             ([SynTypeDefn
                 (SynComponentInfo
                    ([], None, [],
                     Some (LongIdent (SynLongIdent ([T], [], [None]))),
                     PreXmlDoc ((8,0), FSharp.Compiler.Xml.XmlDocCollector),
                     false, None, (8,5--8,6)),
                  Simple
                    (Union
                       (None,
                        [SynUnionCase
                           ([], SynIdent (A, None), Fields [],
                            PreXmlDoc ((8,9), FSharp.Compiler.Xml.XmlDocCollector),
                            None, (8,11--8,12), { BarRange = Some (8,9--8,10)
                                                  OfKeyword = None })],
                        (8,9--8,12)), (8,9--8,12)), [], None, (8,5--8,12),
                  { LeadingKeyword = Type (8,0--8,4)
                    EqualsRange = Some (8,7--8,8)
                    WithKeyword = None })], (8,0--8,12))],
          PreXmlDoc ((1,0), FSharp.Compiler.Xml.XmlDocCollector), [], None,
          (1,0--8,12), { LeadingKeyword = Module (1,0--1,6) })], (true, true),
      { ConditionalDirectives = []
        WarnDirectives = []
        CodeComments = [] }, set []))

(3,4)-(3,6) parse error Unexpected token '|>' or incomplete expression
