# Extra trusted root certificates

Put PEM root certificates here, one per file, with a `.crt` extension. The API and agent images trust them at build time and the API trusts them at run time. `*.crt` files here are gitignored.

Use this when a network security proxy inspects HTTPS, for example Cloudflare Gateway (WARP) or Zscaler. Without the proxy's root, `dotnet restore` fails with `UntrustedRoot`, and the API cannot reach Gemini, TypeSafe or the hackathon server.

Export a root from the macOS Keychain, for example:

```bash
security find-certificate -c "Gateway CA - Cloudflare Managed" -p > certs/cloudflare-gateway.crt
```

Then rebuild with `docker compose up --build`. With no `.crt` files here, the images are unchanged.
