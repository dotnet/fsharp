module ImmutableEqualityCases

open System
open System.Collections.Generic
open System.Collections.Immutable

let dictionary = ImmutableDictionary.Create<int, string>().Add(1, "one")
let otherDictionary = ImmutableDictionary.Create<int, string>().Add(1, "one")
let hashSet = ImmutableHashSet.Create<int>().Add(1)
let otherHashSet = ImmutableHashSet.Create<int>().Add(1)
let array = ImmutableArray.Create<int>().Add(1)

let dictionaryEquals = dictionary.Equals(otherDictionary)
let dictionaryEqual = dictionary = otherDictionary
let dictionaryNotEqual = dictionary <> otherDictionary
let setEquals = hashSet.Equals(otherHashSet)
let setEqual = hashSet = otherHashSet
let setNotEqual = hashSet <> otherHashSet
let qualified = Operators.(=) dictionary otherDictionary
let operatorValue = (=) hashSet otherHashSet
let parenthesized = (dictionary).Equals((otherDictionary))
let castArgument = dictionary.Equals(box otherDictionary)
let castReceiver = (dictionary :> obj).Equals(otherDictionary)
let boxedEquality = box dictionary = box otherDictionary
let interfaceReceiver = (dictionary :> IReadOnlyDictionary<int, string>).Equals(otherDictionary)

let dictionaryObject: obj = dictionary
let otherObject: obj = otherDictionary
let objectReceiver = dictionaryObject.Equals(otherDictionary)
let objectArgument = dictionary.Equals(otherObject)
let objectEquality = dictionaryObject = otherObject
let staticEquals = Object.Equals(dictionary, otherDictionary)
let staticSetEquals = Object.Equals(hashSet, otherHashSet)
let referenceEquals = Object.ReferenceEquals(dictionary, otherDictionary)
let differentCollections = dictionary.Equals(hashSet)
let scalarArgument = dictionary.Equals(1)
let arrayEquals = array.Equals(array)
let arrayEqual = array = array
let listEqual = [ 1 ] = [ 1 ]
let tupleEqual = (dictionary, 1) = (otherDictionary, 1)
let genericEqual left right = left = right
let genericCall = genericEqual dictionary otherDictionary
let group: obj -> bool = dictionary.Equals
let methodGroupCall = group otherDictionary
let piped = (dictionary, otherDictionary) ||> (=)
let named = nameof dictionary
let objectFactory () : obj = dictionary
let factoryEquals = (objectFactory()).Equals(otherDictionary)
type DictionaryAlias = ImmutableDictionary<int, string>
let aliasEqual (left: DictionaryAlias) (right: DictionaryAlias) = left = right

let shadow () =
    let (=) (_: ImmutableDictionary<int, string>) (_: ImmutableDictionary<int, string>) = false
    dictionary = otherDictionary

let suppressed () =
    #nowarn "GRA-IMMUTABLECOLLECTIONEQUALITY-001"
    dictionary.Equals(otherDictionary)
    #warnon "GRA-IMMUTABLECOLLECTIONEQUALITY-001"
