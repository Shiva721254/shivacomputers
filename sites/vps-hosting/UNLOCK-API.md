# Shiva Assist Mollie iDEAL Unlock API — Owner VPS Activation Runbook

This optional service powers `/api/v1/unlock/*` on `assist.shivacomputers.nl` (Mollie iDEAL checkout, server-side webhook verification, and offline ECDSA P-256 `SHIVA-1` unlock token signing).

It stays **off by default** until the owner creates `/srv/web/config/unlock-api.env` and `/srv/web/config/unlock-api.enabled` on the STRATO VPS. Never commit real API keys or signing keys to Git.

## 1. Generate ECDSA P-256 signing key pair (on the VPS)

```bash
openssl ecparam -name prime256v1 -genkey -noout -out /tmp/unlock-private.pem
openssl ec -in /tmp/unlock-private.pem -pubout -out /tmp/unlock-public.pem
cat /tmp/unlock-public.pem
```

Copy the printed **public key** (`-----BEGIN PUBLIC KEY----- ... -----END PUBLIC KEY-----`) into `EntitlementStore.DefaultPublicKeyPem` in `products/shiva-assist/src/ShivaAssist.Core/Licensing/EntitlementStore.cs` before publishing your signed customer build.

## 2. Store your Mollie API key & private signing key on the VPS (owner-only)

Create `/srv/web/config/unlock-api.env` (mode `600`, root-owned):

```bash
sudo install -m 600 /dev/null /srv/web/config/unlock-api.env
# Edit /srv/web/config/unlock-api.env using products/shiva-assist/src/ShivaAssist.UnlockApi/.env.example as template:
#   MOLLIE_API_KEY=live_...   (or test_... for test mode)
#   UNLOCK_PRICE_EUR=19.00
#   UNLOCK_PUBLIC_BASE_URL=https://assist.shivacomputers.nl
#   UNLOCK_SIGNING_PRIVATE_KEY_PEM="-----BEGIN PRIVATE KEY-----\n...\n-----END PRIVATE KEY-----"
#   UNLOCK_TOKEN_DAYS=30
sudo rm -f /tmp/unlock-private.pem /tmp/unlock-public.pem
```

## 3. Build image, enable overlay, and route `/api/v1/unlock/*`

```bash
cd /srv/web/src
sudo docker build -f sites/vps-hosting/unlock-api.Dockerfile -t shiva-web/unlock-api:latest .
sudo touch /srv/web/config/unlock-api.enabled
# In /srv/web/caddy/enabled/assist-site.caddy, add before reverse_proxy assist-site:8080:
#   handle /api/v1/unlock/* {
#       reverse_proxy unlock-api:8080
#   }
# Then recreate Caddy + start unlock-api via lib.sh compose and verify:
curl -sS https://assist.shivacomputers.nl/api/v1/unlock/health
```

## 4. Rollback (disable)

```bash
sudo rm -f /srv/web/config/unlock-api.enabled
# Remove the handle /api/v1/unlock/* block from /srv/web/caddy/enabled/assist-site.caddy and reload Caddy.
```
