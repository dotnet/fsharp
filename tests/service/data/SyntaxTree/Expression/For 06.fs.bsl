ImplFile
  (ParsedImplFileInput
     ("/root/Expression/For 06.fs", false, QualifiedNameOfFile Module, [],
      [SynModuleOrNamespace
         ([Module], false, NamedModule,
          [Let
             (false,
              [SynBinding
                 (None, Normal, false, false, [],
                  PreXmlDoc ((3,0), FSharp.Compiler.Xml.XmlDocCollector),
                  SynValData
                    (None, SynValInfo ([], SynArgInfo ([], false, None)), None),
                  Wild (3,4--3,5), None,
                  ForEach
                    (Yes (4,4--4,7), Yes (4,10--4,12), SeqExprOnly false, true,
                     Wild (4,8--4,9), Const (Int32 1, (4,13--4,14)),
                     Const (Int32 2, (5,4--5,5)), (4,4--5,5)), (3,4--3,5),
                  NoneAtLet, { LeadingKeyword = Let (3,0--3,3)
                               InlineKeyword = None
                               EqualsRange = Some (3,6--3,7) })], (3,0--5,5),
              { InKeyword = None });
           Expr (Const (Int32 3, (7,0--7,1)), (7,0--7,1))],
          PreXmlDoc ((1,0), FSharp.Compiler.Xml.XmlDocCollector), [], None,
          (1,0--7,1), { LeadingKeyword = Module (1,0--1,6) })], (true, true),
      { ConditionalDirectives = []
        WarnDirectives = []
        CodeComments = [] }, set []))

(4,4)-(4,7) parse error Missing 'do' in 'for' expression. Expected 'for <pat> in <expr> do <expr>'.
