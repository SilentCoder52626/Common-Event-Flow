# syntax=docker/dockerfile:1
# CommonEventFlow web app: the production build served by nginx, which also forwards /api to the
# API container. docker build -t eventflow-web .   Runtime setting: API_UPSTREAM (default api:8080).

FROM node:20-alpine AS build
WORKDIR /src
COPY package.json package-lock.json ./
RUN npm ci --no-audit --no-fund
COPY . .
# Typecheck and build, as CI does.
RUN npm run build
# The served policy header is the one in the built page (vite.config.ts), plus frame-ancestors.
RUN csp="$(sed -n 's/.*http-equiv="Content-Security-Policy" content="\([^"]*\)".*/\1/p' dist/index.html)" \
    && test -n "$csp" \
    && sed "s|__CSP__|$csp|" nginx/security-headers.conf > /tmp/security-headers.conf

FROM nginxinc/nginx-unprivileged:1.27-alpine AS web
ENV API_UPSTREAM=api:8080
COPY nginx/default.conf.template /etc/nginx/templates/default.conf.template
COPY --from=build /tmp/security-headers.conf /etc/nginx/snippets/security-headers.conf
COPY --from=build /src/dist /usr/share/nginx/html
EXPOSE 8080
HEALTHCHECK --interval=15s --timeout=5s --start-period=10s --retries=3 \
    CMD wget -q -O /dev/null http://127.0.0.1:8080/ || exit 1
