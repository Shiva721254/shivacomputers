# SC-BMS image: one container with Apache + PHP serving the API and the built Vue app.
# Stage 1 builds the frontend, stage 2 installs PHP dependencies, stage 3 is the runtime.

FROM node:22-alpine AS frontend
WORKDIR /app/frontend
COPY frontend/package.json frontend/package-lock.json ./
RUN npm ci
COPY frontend/ ./
RUN mkdir -p ../backend/public && npm run build

FROM composer:2 AS vendor
WORKDIR /app
COPY backend/composer.json ./
RUN composer install --no-dev --no-interaction --prefer-dist --optimize-autoloader --no-scripts

# Release files for STRATO (shared hosting, no Docker there):
#   docker build --target release --output dist .
FROM scratch AS release
COPY backend/ /scbms/
COPY --from=vendor /app/vendor /scbms/vendor
COPY --from=frontend /app/backend/public/app.html /scbms/public/app.html
COPY --from=frontend /app/backend/public/assets /scbms/public/assets

FROM php:8.3-apache
RUN docker-php-ext-install pdo_mysql \
 && a2enmod rewrite headers \
 && sed -ri 's!/var/www/html!/var/www/backend/public!g' /etc/apache2/sites-available/000-default.conf \
 && printf '<Directory /var/www/backend/public>\n  AllowOverride All\n  Require all granted\n</Directory>\n' > /etc/apache2/conf-enabled/scbms.conf
WORKDIR /var/www/backend
COPY backend/ ./
COPY --from=vendor /app/vendor ./vendor
COPY --from=frontend /app/backend/public/app.html ./public/app.html
COPY --from=frontend /app/backend/public/assets ./public/assets
COPY docker/entrypoint.sh /usr/local/bin/scbms-entrypoint
RUN chmod +x /usr/local/bin/scbms-entrypoint && chown -R www-data:www-data /var/www/backend
ENTRYPOINT ["scbms-entrypoint"]
CMD ["apache2-foreground"]
