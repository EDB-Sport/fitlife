#!/bin/sh
# Check only (#1392): the gateway trusts Pebble's test CA, so the ACME module can reach https://pebble:14000/dir.
# The image's entrypoint runs it before it renders the templates. Azure trusts only the image's system CA bundle.
set -eu
# nginx -t runs without Pebble (--no-deps), so there is no CA to trust yet.
[ -f /pebble-certs/pebble.minica.pem ] || exit 0
cat /pebble-certs/pebble.minica.pem >> /etc/ssl/certs/ca-certificates.crt
