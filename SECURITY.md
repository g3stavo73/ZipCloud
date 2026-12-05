# Security policy

## Supported versions

| Version | Supported |
| ------- | --------- |
| 0.1.x   | Yes       |

## Reporting a vulnerability

Please do not open a public issue for a security problem. Use GitHub's private vulnerability reporting:

<https://github.com/g3stavo73/ZipCloud/security/advisories/new>

Include the affected component, reproduction steps, impact and any suggested fix. We will acknowledge the
report and coordinate disclosure.

## Scope

In scope: the Angular console, `@zipcloud/ui`, the C# control plane and the Rust agent.

Out of scope: vulnerabilities in third-party GPU providers, Terraform providers or upstream dependencies that
are already fixed in a supported release. Report those upstream first.

## Handling secrets

The console never stores provider credentials. The short-lived access token and display profile live in
`sessionStorage`; the refresh token is an `HttpOnly`, `SameSite=Lax` cookie that JavaScript cannot read.
Control-plane URLs and UI preferences are kept in `localStorage`. Backend secrets belong in the deployment
environment, not in the repository.

The control plane authenticates users through Microsoft Entra ID or Google Workspace with OIDC and PKCE,
issues signed JWT access tokens, and rotates hashed refresh tokens on every use. Set a strong
`ZIPCLOUD_JWT_KEY` in production; without it the service generates an ephemeral key and invalidates all
tokens on restart. `ZIPCLOUD_API_KEY` remains an optional service-to-service credential via `X-API-Key`.

Role-based authorization, tenant administration, network policy and audit logging are not complete, and
the local development provider does not rent real machines. Do not expose the control plane to the public
internet until those controls are in place.
