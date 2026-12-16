# Security Policy

## Supported Versions

| Version | Supported |
| --- | --- |
| `3.2.x` | Yes |
| `3.1.x` | Security fixes only |
| `< 3.1` | No |

## Reporting a Vulnerability

Please **do not** open public GitHub issues for undisclosed security vulnerabilities.

Instead, report vulnerabilities privately using either of these channels:
1. **GitHub Private Vulnerability Reporting (preferred):** Open a private advisory at `https://github.com/bhnvboy-cell/yukthira/security/advisories/new`.
2. **Direct email:** Send details to **bhnvboy@gmail.com** with `[SECURITY]` in the subject line.

Please include:
- Affected component, endpoint, Razor page, or SQL migration script
- Step-by-step reproduction instructions or proof-of-concept
- Potential impact assessment and any suggested mitigation

## Response Timeline

- **Acknowledgement:** Within **48 hours** of receipt.
- **Triage & Severity Assessment:** Within **5 business days**.
- **Remediation & Disclosure:** Critical/High issues are prioritized for an out-of-band patch release; coordinated public disclosure follows once a fix is available.

## Production Hardening Checklist

1. Externalize `Jwt__Secret`, `Encryption__Key`, and `ConnectionStrings__YuktiraDb` via environment variables or a secret manager (Azure Key Vault, AWS KMS, HashiCorp Vault via `IKeyProvider`).
2. Enforce HTTPS/TLS termination at the reverse proxy (Nginx / Apache / Ingress) with HSTS enabled.
3. Capture the one-time randomly generated initial password printed at first seed in non-Development environments and change all seeded account passwords on first login (`MustChangePassword` is enforced automatically).
4. Enable TOTP/WebAuthn MFA + recovery codes for `SUPER_USER` and `ADMIN` accounts.
5. Configure per-tenant IP allowlists, strict CORS origins, position-based authority (`[RequireAuthority]`), and time-boxed Firefighter Access (EAM) for elevated operations.
