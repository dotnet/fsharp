module GRA_VIRTUALCALL_001Cases

module ``SeqAverageByOnList`` =

    let f () =
        let myList = [1.0 .. 10.0]
        Seq.averageBy id myList // should warn

module ``SeqAverageOnList`` =

    let f () =
        let myList = [ 1.0 .. 10.0 ]
        Seq.average myList // should warn

module ``SeqContainsOnArray`` =

    let f () =
        let myArray = [| 1..10 |]
        Seq.contains 2 myArray // should warn

module ``SeqContainsOnList`` =

    let f () =
        let myList = [1..10]
        Seq.contains 2 myList // should warn

module ``SeqContainsOnSet`` =

    let f () =
        let mySet = set [1..10]
        Seq.contains 2 mySet // should warn

module ``SeqContainsOnTypeAbbreviatedArray`` =

    [<RequireQualifiedAccess>]
    type SyntaxNode =
        | SynPat of int
        | SynType of int

    type SyntaxVisitorPath = SyntaxNode array

    let f (path: SyntaxVisitorPath) =
        Seq.length path // should warn

module ``SeqContainsOnTypeAbbreviatedList`` =

    [<RequireQualifiedAccess>]
    type SyntaxNode =
        | SynPat of int
        | SynType of int

    type SyntaxVisitorPath = SyntaxNode list

    let f (path: SyntaxVisitorPath) =
        Seq.length path // should warn

module ``SeqContainsOnTypeAbbreviatedSet`` =

    [<RequireQualifiedAccess>]
    type SyntaxNode =
        | SynPat of int
        | SynType of int

    type SyntaxVisitorPath = Set<SyntaxNode>

    let f (path: SyntaxVisitorPath) =
        Seq.length path // should warn

module ``SeqFoldOnSet`` =

    let f () =
        let mySet = set [1..10]
        Seq.fold (+) 0 mySet // should warn

module ``SeqLengthOnSet`` =

    let f () =
        let mySet = set [1..10]
        Seq.length mySet // should warn

module ``SeqMaxOnSet`` =

    let f () =
        let mySet = set [1..10]
        Seq.max mySet // should warn

module ``SeqMinOnSet`` =

    let f () =
        let mySet = set [1..10]
        mySet |> Seq.min // should warn

module ``negative ListAverageByOnList`` =

    let f () =
        let myList = [1.0 .. 10.0]
        List.averageBy id myList // should not warn

module ``negative ListAverageOnList`` =

    let f () =
        let myList = [1.0 .. 10.0]
        List.average myList // should not warn

module ``negative ListTransposeOnList`` =

    let f () =
        let myList = [ [1]; [2]; [3] ]
        List.transpose myList // should not warn

module ``negative SeqAppendOnSeqAndList`` =

    let f () =
        let mySeq = Seq.ofList [1..10]
        let myList = [100..1000]
        Seq.append mySeq myList // should not warn

module ``negative SeqAppendOnSet`` =

    let f () =
        let mySet1 = set [1..10]
        let mySet2 = set [7..10]
        Seq.append mySet1 mySet2 // should not warn

module ``negative SeqAppendOnTwoLists`` =

    let f () =
        let myList1 = [1..10]
        let myList2 = [100..1000]
        Seq.append myList1 myList2 // should warn

module ``negative SeqAppendOnTwoSeqs`` =

    let f () =
        let mySeq1 = Seq.ofList [1..10]
        let mySeq2 = Seq.ofList [100..1000]
        Seq.append mySeq1 mySeq2 // should not warn

module ``negative SeqAverageOnSet`` =

    let f () =
        let mySet = set [1.0 .. 10.0]
        Seq.average mySet // should not warn

module ``negative SeqCollectOnList`` =

    let findAllFilesRecursively (folder: string) : string array = Array.empty

    let x (folders: string list) = 
        seq {
            yield! (Seq.collect findAllFilesRecursively folders)
        }

module ``negative SeqExceptOnSetAndList`` =

    let f () =
        let myList = [3;5]
        let mySet = set [1..10]
        Seq.except myList mySet // should not warn

module ``negative SeqExceptOnSetAndSet`` =

    let f () =
        let mySet1 = set [3;5]
        let mySet2 = set [1..10]
        Seq.except mySet1 mySet2 // should warn

module ``negative SeqIsEmptyOnArray`` =

    let f () =
        let myArray = [| 1..10 |]
        Seq.isEmpty myArray // should warn

module ``negative SeqIsEmptyOnSet`` =

    let f () =
        let mySet = set [ 1..10 ]
        Seq.isEmpty mySet // should warn

module ``negative SeqMap3OnLists`` =

    let f () =
        let myList1 = [100..1000]
        let myList2 = [100..1000]
        let myList3 = [100..1000]
        Seq.map3 (fun x y z -> x + y + z) myList1 myList2 myList3 // should warn

module ``negative SeqMap3OnSeqsAndList`` =

    let f () =
        let mySeq1 = Seq.ofList [1..10]
        let mySeq2 = Seq.ofList [1..10]
        let myList = [100..1000]
        Seq.map3 (fun x y z -> x + y + z) mySeq1 myList mySeq2 // should not warn

module ``negative SeqRevOnSet`` =

    let f () =
        let mySet = set [1..10]
        Seq.rev mySet // should not warn

module ``negative SeqTransposeOnList`` =

    let f () =
        let myList = [ [1]; [2]; [3] ]
        Seq.transpose myList // should not warn

module ``negative SeqTryFindOnResizeArray`` =

    let f () =
        let rs = ResizeArray()
        Seq.tryFind (fun _ -> true) rs // should not warn

module ``negative SetContainsOnSet`` =

    let f () =
        let mySet = set [1..10]
        Set.contains 2 mySet // should not warn

module ``negative SetFoldOnSet`` =

    let f () =
        let mySet = set [1..10]
        Set.fold (+) 0 mySet // should not warn

module ``negative SystemCollectionsGenericList`` =

    let list = System.Collections.Generic.List<int>()
    let h = Seq.head list
