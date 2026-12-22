ImplFile
  (ParsedImplFileInput
     ("/root/Expression/Match - Missing 02.fs", false, QualifiedNameOfFile M, [],
      [SynModuleOrNamespace
         ([M], false, NamedModule,
          [Let
             (false,
              [SynBinding
                 (None, Normal, false, false, [],
                  PreXmlDoc ((3,0), FSharp.Compiler.Xml.XmlDocCollector),
                  SynValData
                    (None, SynValInfo ([[]], SynArgInfo ([], false, None)), None),
                  LongIdent
                    (SynLongIdent ([f], [], [None]), None, None,
                     Pats [Paren (Const (Unit, (3,6--3,8)), (3,6--3,8))], None,
                     (3,4--3,8)), None,
                  App
                    (NonAtomic, false, Ident async,
                     ComputationExpr
                       (false,
                        Sequential
                          (SuppressNeither, true,
                           ArbitraryAfterError ("matchBang", (5,8--5,14)),
                           YieldOrReturn
                             ((false, true), Const (Int32 1, (6,15--6,16)),
                              (6,8--6,16),
                              { YieldOrReturnKeyword = (6,8--6,14) }),
                           (5,8--6,16), { SeparatorRange = None }), (4,10--7,5)),
                     (4,4--7,5)), (3,4--3,8), NoneAtLet,
                  { LeadingKeyword = Let (3,0--3,3)
                    InlineKeyword = None
                    EqualsRange = Some (3,9--3,10) })], (3,0--7,5),
              { InKeyword = None });
           Expr (ArbitraryAfterError ("match", (9,0--9,5)), (9,0--9,5))],
          PreXmlDoc ((1,0), FSharp.Compiler.Xml.XmlDocCollector), [], None,
          (1,0--9,5), { LeadingKeyword = Module (1,0--1,6) })], (true, true),
      { ConditionalDirectives = []
        WarnDirectives = []
        CodeComments = [] }, set []))

(5,15)-(6,8) parse error Incomplete structured construct at or before this point in expression
(9,6)-(9,10) parse error Unexpected keyword 'with' in expression
