# Build the SPA, then serve it with an unprivileged nginx (listens on 8080, runs as uid 101).
FROM node:24-alpine AS build
WORKDIR /app
COPY package.json package-lock.json ./
RUN npm ci --ignore-scripts --no-audit --no-fund
COPY . .
RUN npx ng build

FROM nginxinc/nginx-unprivileged:1.29-alpine
COPY nginx/default.conf.template /etc/nginx/templates/default.conf.template
COPY --chmod=755 nginx/40-config-json.sh /docker-entrypoint.d/40-config-json.sh
# uid 101 must be able to rewrite config.json at start-up.
COPY --chown=101:101 --from=build /app/dist/medical-center-ui/browser /usr/share/nginx/html
EXPOSE 8080
