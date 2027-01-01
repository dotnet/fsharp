ImplFile
  (ParsedImplFileInput
     ("/root/Type/Union - Missing equals 02.fs", false,
      QualifiedNameOfFile Module, [],
      [SynModuleOrNamespace
         ([Module], false, NamedModule,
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
                            PreXmlDoc ((5,0), FSharp.Compiler.Xml.XmlDocCollector),
                            None, (4,0--5,3), { BarRange = Some (5,0--5,1)
                                                OfKeyword = None });
                         SynUnionCase
                           ([], SynIdent (B, None),
                            Fields
                              [SynField
                                 ([], false, None,
                                  LongIdent (SynLongIdent ([int], [], [None])),
                                  false,
                                  PreXmlDoc ((6,7), FSharp.Compiler.Xml.XmlDocCollector),
                                  None, (6,7--6,10), { LeadingKeyword = None
                                                       MutableKeyword = None })],
                            PreXmlDoc ((6,0), FSharp.Compiler.Xml.XmlDocCollector),
                            None, (6,2--6,10), { BarRange = Some (6,0--6,1)
                                                 OfKeyword = Some (6,4--6,6) })],
                        (4,0--6,10)), (4,0--6,10)), [], None, (3,5--6,10),
                  { LeadingKeyword = Type (3,0--3,4)
                    EqualsRange = None
                    WithKeyword = None })], (3,0--6,10));
           Let
             (false,
              [SynBinding
                 (None, Normal, false, false, [],
                  PreXmlDoc ((8,0), FSharp.Compiler.Xml.XmlDocCollector),
                  SynValData
                    (None, SynValInfo ([], SynArgInfo ([], false, None)), None),
                  Named (SynIdent (x, None), false, None, (8,4--8,5)), None,
                  Const (Int32 1, (8,8--8,9)), (8,4--8,5), Yes (8,0--8,9),
                  { LeadingKeyword = Let (8,0--8,3)
                    InlineKeyword = None
                    EqualsRange = Some (8,6--8,7) })], (8,0--8,9),
              { InKeyword = None })],
          PreXmlDoc ((1,0), FSharp.Compiler.Xml.XmlDocCollector), [], None,
          (1,0--8,9), { LeadingKeyword = Module (1,0--1,6) })], (true, true),
      { ConditionalDirectives = []
        WarnDirectives = []
        CodeComments = [] }, set []))

(5,0)-(5,1) parse error Missing '=' in type definition.
