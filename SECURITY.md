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

The console never stores provider credentials. Control-plane URLs and UI preferences are kept in
`localStorage`; do not put tokens or private keys there. Backend secrets belong in the deployment environment,
not in the repository.
