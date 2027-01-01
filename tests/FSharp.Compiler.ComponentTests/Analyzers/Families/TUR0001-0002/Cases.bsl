CasesB.fs(7,8-7,17): Error TUR0001: API method 'GetThings' carries no authorisation classification. Add one of [<RequiresRole>], [<RequiresClaim>], [<TenantScoped>], [<AllowAnonymous>], or [<PublicEndpoint>] — otherwise ToolUp.Remoting refuses to start when this record is composed (Phase 69d).
  fix Add a classification placeholder: (7,8-7,8)  -> [<AllowAnonymous>] 
CasesB.fs(8,8-8,17): Error TUR0001: API method 'SaveThing' carries no authorisation classification. Add one of [<RequiresRole>], [<RequiresClaim>], [<TenantScoped>], [<AllowAnonymous>], or [<PublicEndpoint>] — otherwise ToolUp.Remoting refuses to start when this record is composed (Phase 69d).
  fix Add a classification placeholder: (8,8-8,8)  -> [<AllowAnonymous>] 
CasesB.fs(24,8-24,13): Error TUR0001: API method 'Naked' carries no authorisation classification. Add one of [<RequiresRole>], [<RequiresClaim>], [<TenantScoped>], [<AllowAnonymous>], or [<PublicEndpoint>] — otherwise ToolUp.Remoting refuses to start when this record is composed (Phase 69d).
  fix Add a classification placeholder: (24,8-24,8)  -> [<AllowAnonymous>] 
CasesB.fs(74,8-74,17): Error TUR0001: API method 'GetThings' carries no authorisation classification. Add one of [<RequiresRole>], [<RequiresClaim>], [<TenantScoped>], [<AllowAnonymous>], or [<PublicEndpoint>] — otherwise ToolUp.Remoting refuses to start when this record is composed (Phase 69d).
  fix Add a classification placeholder: (74,8-74,8)  -> [<AllowAnonymous>] 
