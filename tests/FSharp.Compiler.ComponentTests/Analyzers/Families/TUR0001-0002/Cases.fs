namespace ToolUp.Platform

type RequiresRoleAttribute(_value: string) = inherit System.Attribute()
type RequiresClaimAttribute(_value: string) = inherit System.Attribute()
type TenantScopedAttribute() = inherit System.Attribute()
type AllowAnonymousAttribute() = inherit System.Attribute()
type PublicEndpointAttribute() = inherit System.Attribute()
type PiiSafeAttribute() = inherit System.Attribute()
type AuditAttribute(_value: string) = inherit System.Attribute()

namespace Contracts.Markers

type NotRemotingApiAttribute() = inherit System.Attribute()
