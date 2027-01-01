module GRA_JSONOPTS_001Cases
open System.Text.Json

module ``Deserialize call with ctor`` =


    let f (json: string) (jsonStream: System.IO.Stream) =
        let _ = JsonSerializer.Deserialize<string>(json, JsonSerializerOptions ())
        let _ = JsonSerializer.DeserializeAsync<string>(jsonStream, JsonSerializerOptions ())
        let _ = JsonSerializer.DeserializeAsyncEnumerable<string>(jsonStream, JsonSerializerOptions ())
        ()

module ``Deserialize calls with new ctor`` =



    let f (json: string) (jsonStream: System.IO.Stream) =
        let _ = JsonSerializer.Deserialize<string>(json, new JsonSerializerOptions ())
        let _ = JsonSerializer.DeserializeAsync<string>(jsonStream, new JsonSerializerOptions ())
        let _ = JsonSerializer.DeserializeAsyncEnumerable<string>(jsonStream, new JsonSerializerOptions ())
        ()

module ``Serialize call with cached options`` =



    let cachedOptions = new JsonSerializerOptions ()

    let f (json: string) (jsonStream: System.IO.Stream) =
        let _ = JsonSerializer.Serialize<string>(json, cachedOptions)
        let _ = JsonSerializer.SerializeAsync<string>(jsonStream, json, cachedOptions)
        let _ = JsonSerializer.SerializeToDocument<string>(json, cachedOptions)
        let _ = JsonSerializer.SerializeToElement<string>(json, cachedOptions)
        let _ = JsonSerializer.SerializeToNode<string>(json, cachedOptions)
        let _ = JsonSerializer.SerializeToUtf8Bytes<string>(json, cachedOptions)
        ()

module ``Serialize call with ctor`` =



    let f (json: string) (jsonStream: System.IO.Stream) =
        let _ = JsonSerializer.Serialize<string>(json, new JsonSerializerOptions ())
        let _ = JsonSerializer.SerializeAsync<string>(jsonStream, json, new JsonSerializerOptions ())
        let _ = JsonSerializer.SerializeToDocument<string>(json, new JsonSerializerOptions ())
        let _ = JsonSerializer.SerializeToElement<string>(json, new JsonSerializerOptions ())
        let _ = JsonSerializer.SerializeToNode<string>(json, new JsonSerializerOptions ())
        let _ = JsonSerializer.SerializeToUtf8Bytes<string>(json, new JsonSerializerOptions ())
        ()

module ``Serialize calls with new ctor`` =



    let f (json: string) (jsonStream: System.IO.Stream) =
        let _ = JsonSerializer.Serialize<string>(json, new JsonSerializerOptions ())
        let _ = JsonSerializer.SerializeAsync<string>(jsonStream, json, new JsonSerializerOptions ())
        let _ = JsonSerializer.SerializeToDocument<string>(json, new JsonSerializerOptions ())
        let _ = JsonSerializer.SerializeToElement<string>(json, new JsonSerializerOptions ())
        let _ = JsonSerializer.SerializeToNode<string>(json, new JsonSerializerOptions ())
        let _ = JsonSerializer.SerializeToUtf8Bytes<string>(json, new JsonSerializerOptions ())
        ()
