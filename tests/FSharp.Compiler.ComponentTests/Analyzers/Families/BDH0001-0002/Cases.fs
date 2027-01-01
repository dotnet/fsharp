module BDH0001_0002Cases
open System.Security.Cryptography
open System.Text

module ``Check MD5CryptoServiceProvider binding`` =

    let foo () =
        use md5 = new MD5CryptoServiceProvider()
        md5.ComputeHash(UTF8Encoding().GetBytes("foo"))

module ``Check MD5 Create() binding`` =



    let foo () =
        use md5 = MD5.Create()
        md5.ComputeHash(UTF8Encoding().GetBytes("foo"))

module ``Check SHACryptoServiceProvider binding`` =



    let foo () =
        use sha1 = new SHA1CryptoServiceProvider()
        sha1.ComputeHash(UTF8Encoding().GetBytes("foo"))

module ``Check SHACryptoServiceProvider ctor`` =



    let foo () =
        (new SHA1CryptoServiceProvider()).ComputeHash(UTF8Encoding().GetBytes("foo"))

module ``Check SHA1 Create() binding`` =



    let foo () =
        use sha1 = SHA1.Create()
        sha1.ComputeHash(UTF8Encoding().GetBytes("foo"))

module ``Strong algorithms do not trigger`` =
    let sha256 () = System.Security.Cryptography.SHA256.Create()
    let sha512 () = System.Security.Cryptography.SHA512.Create()
