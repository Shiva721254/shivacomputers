# Production image for one Shiva Computers website on the STRATO VPS.
# Build from the sites/ folder, for example:
#   docker build -f vps-hosting/site.Dockerfile --build-arg SITE=main-web --build-arg PHP_VERSION=8.2 -t shiva-web/main-web:abc1234 .
# The container runs Apache as www-data on port 8080, behind the Caddy reverse proxy (see compose.yml).

ARG PHP_VERSION=8.3

# Stage 1: the site's files plus production Composer packages, without tests, docs or tools.
# (vendor/ is never in Git; the local test pre-installs it because its build containers have no internet.)
FROM composer:2 AS files
ARG SITE
ARG REVISION=unknown
WORKDIR /app
COPY ${SITE}/ ./
RUN test -n "${SITE}" \
    && if [ -f composer.lock ] && [ ! -d vendor ]; then composer install --no-dev --optimize-autoloader --no-interaction --no-progress --no-scripts --ignore-platform-reqs; fi \
    && if [ -d public ]; then printf '%s\n' "${REVISION}" > public/release.txt; fi \
    && rm -rf tests docs tools dist storage ops .phpunit.cache phpunit.xml Dockerfile docker-compose.yml ./*.md

# Stage 2: Apache + PHP, non-root, read-only friendly.
FROM php:${PHP_VERSION}-apache
ARG SITE
ARG WITH_MSMTP=0
RUN if [ "${WITH_MSMTP}" = "1" ]; then \
        apt-get update && apt-get install -y --no-install-recommends msmtp ca-certificates && rm -rf /var/lib/apt/lists/*; \
    fi \
    && a2enmod rewrite headers remoteip setenvif \
    && a2disconf other-vhosts-access-log \
    && rm -f /etc/apache2/sites-enabled/000-default.conf
COPY vps-hosting/apache/ports.conf /etc/apache2/ports.conf
COPY vps-hosting/apache/site.conf /etc/apache2/sites-enabled/site.conf
COPY vps-hosting/php/production.ini /usr/local/etc/php/conf.d/zz-production.ini
COPY --from=files --chown=root:root /app /var/www/html
RUN mkdir -p /var/lib/site-storage && chown www-data:www-data /var/lib/site-storage
LABEL org.opencontainers.image.title="shiva-web/${SITE}"
USER www-data
EXPOSE 8080
