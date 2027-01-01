module FRANK001_002Cases
open Frank.Builder
open Frank.Datastar

module ``AllMethodsOnce`` =

    let handler (ctx: Microsoft.AspNetCore.Http.HttpContext) =
        task { return () }

    // This should NOT trigger any warnings - one of each method
    let allMethodsResource =
        resource "/test" {
            get handler
            post handler
            put handler
            delete handler
            patch handler
            head handler
            options handler
            connect handler
            trace handler
        }

module ``DatastarConflict`` =




    let handler (ctx: Microsoft.AspNetCore.Http.HttpContext) =
        task { return () }

    let datastarHandler (ctx: Microsoft.AspNetCore.Http.HttpContext) =
        task { return () }

    // This should trigger FRANK001 warning - datastar defaults to GET, conflicts with explicit get
    let datastarConflictResource =
        resource "/test" {
            datastar datastarHandler  // Registers GET by default
            get handler               // Duplicate GET - should warn
        }

module ``DatastarNoConflict`` =




    let handler (ctx: Microsoft.AspNetCore.Http.HttpContext) =
        task { return () }

    let datastarHandler (ctx: Microsoft.AspNetCore.Http.HttpContext) =
        task { return () }

    // This should NOT trigger any warnings - datastar defaults to GET, post is different
    let datastarNoConflictResource =
        resource "/test" {
            datastar datastarHandler  // Registers GET by default
            post handler              // POST is a different method - no conflict
        }

module ``DatastarWithPost`` =



    open Microsoft.AspNetCore.Http

    let handler (ctx: HttpContext) =
        task { return () }

    let datastarHandler (ctx: HttpContext) =
        task { return () }

    // This should trigger FRANK001 warning - datastar with explicit POST conflicts with post
    let datastarWithPostResource =
        resource "/test" {
            datastar HttpMethods.Post datastarHandler  // Registers POST
            post handler                               // Duplicate POST - should warn
        }

module ``DistinctAccepts`` =



    let jsonHandler (ctx: Microsoft.AspNetCore.Http.HttpContext) =
        task { return () }

    let htmlHandler (ctx: Microsoft.AspNetCore.Http.HttpContext) =
        task { return () }

    // This should NOT trigger any warnings -- different media types
    let distinctAcceptsResource =
        resource "/test" {
            get (negotiate {
                accepts "application/json" jsonHandler
                accepts "text/html" htmlHandler
            })
        }

module ``DuplicateAccepts`` =



    let jsonHandler (ctx: Microsoft.AspNetCore.Http.HttpContext) =
        task { return () }

    let anotherJsonHandler (ctx: Microsoft.AspNetCore.Http.HttpContext) =
        task { return () }

    // This should trigger FRANK002 -- "application/json" registered twice
    let duplicateAcceptsResource =
        resource "/test" {
            get (negotiate {
                accepts "application/json" jsonHandler
                accepts "application/json" anotherJsonHandler // Duplicate media type -- should warn
            })
        }

module ``DuplicateConnect`` =



    let handler1 (ctx: Microsoft.AspNetCore.Http.HttpContext) =
        task { return () }

    let handler2 (ctx: Microsoft.AspNetCore.Http.HttpContext) =
        task { return () }

    // This should trigger FRANK001 warning - duplicate CONNECT handler
    let duplicateConnectResource =
        resource "/test" {
            connect handler1
            connect handler2  // Duplicate CONNECT - should warn
        }

module ``DuplicateDelete`` =



    let handler1 (ctx: Microsoft.AspNetCore.Http.HttpContext) =
        task { return () }

    let handler2 (ctx: Microsoft.AspNetCore.Http.HttpContext) =
        task { return () }

    // This should trigger FRANK001 warning - duplicate DELETE handler
    let duplicateDeleteResource =
        resource "/test" {
            delete handler1
            delete handler2  // Duplicate DELETE - should warn
        }

module ``DuplicateGet`` =



    let handler1 (ctx: Microsoft.AspNetCore.Http.HttpContext) =
        task { return () }

    let handler2 (ctx: Microsoft.AspNetCore.Http.HttpContext) =
        task { return () }

    // This should trigger FRANK001 warning - duplicate GET handler
    let duplicateGetResource =
        resource "/test" {
            get handler1
            get handler2  // Duplicate GET - should warn
        }

module ``DuplicateHead`` =



    let handler1 (ctx: Microsoft.AspNetCore.Http.HttpContext) =
        task { return () }

    let handler2 (ctx: Microsoft.AspNetCore.Http.HttpContext) =
        task { return () }

    // This should trigger FRANK001 warning - duplicate HEAD handler
    let duplicateHeadResource =
        resource "/test" {
            head handler1
            head handler2  // Duplicate HEAD - should warn
        }

module ``DuplicateOptions`` =



    let handler1 (ctx: Microsoft.AspNetCore.Http.HttpContext) =
        task { return () }

    let handler2 (ctx: Microsoft.AspNetCore.Http.HttpContext) =
        task { return () }

    // This should trigger FRANK001 warning - duplicate OPTIONS handler
    let duplicateOptionsResource =
        resource "/test" {
            options handler1
            options handler2  // Duplicate OPTIONS - should warn
        }

module ``DuplicatePatch`` =



    let handler1 (ctx: Microsoft.AspNetCore.Http.HttpContext) =
        task { return () }

    let handler2 (ctx: Microsoft.AspNetCore.Http.HttpContext) =
        task { return () }

    // This should trigger FRANK001 warning - duplicate PATCH handler
    let duplicatePatchResource =
        resource "/test" {
            patch handler1
            patch handler2  // Duplicate PATCH - should warn
        }

module ``DuplicatePost`` =



    let handler1 (ctx: Microsoft.AspNetCore.Http.HttpContext) =
        task { return () }

    let handler2 (ctx: Microsoft.AspNetCore.Http.HttpContext) =
        task { return () }

    // This should trigger FRANK001 warning - duplicate POST handler
    let duplicatePostResource =
        resource "/test" {
            post handler1
            post handler2  // Duplicate POST - should warn
        }

module ``DuplicatePut`` =



    let handler1 (ctx: Microsoft.AspNetCore.Http.HttpContext) =
        task { return () }

    let handler2 (ctx: Microsoft.AspNetCore.Http.HttpContext) =
        task { return () }

    // This should trigger FRANK001 warning - duplicate PUT handler
    let duplicatePutResource =
        resource "/test" {
            put handler1
            put handler2  // Duplicate PUT - should warn
        }

module ``DuplicateTrace`` =



    let handler1 (ctx: Microsoft.AspNetCore.Http.HttpContext) =
        task { return () }

    let handler2 (ctx: Microsoft.AspNetCore.Http.HttpContext) =
        task { return () }

    // This should trigger FRANK001 warning - duplicate TRACE handler
    let duplicateTraceResource =
        resource "/test" {
            trace handler1
            trace handler2  // Duplicate TRACE - should warn
        }

module ``MultipleResources`` =



    let handler (ctx: Microsoft.AspNetCore.Http.HttpContext) =
        task { return () }

    // This should NOT trigger any warnings - different resources can have same method
    let resource1 =
        resource "/resource1" {
            get handler
        }

    let resource2 =
        resource "/resource2" {
            get handler
        }

module ``ValidSingleHandlers`` =



    let handler (ctx: Microsoft.AspNetCore.Http.HttpContext) =
        task { return () }

    // This should NOT trigger any warnings - different HTTP methods
    let validResource =
        resource "/test" {
            get handler
            post handler
        }
