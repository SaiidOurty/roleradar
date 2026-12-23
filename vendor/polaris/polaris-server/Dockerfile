# The Polaris server. Build it from this folder; mount or copy your polaris.config.json to /config.
FROM node:24.11.1-alpine3.22 AS build
WORKDIR /app
ENV ASTRO_TELEMETRY_DISABLED=1
COPY package.json package-lock.json ./
RUN npm ci --no-audit --no-fund
COPY . .
RUN npm run build

FROM node:24.11.1-alpine3.22 AS deps
WORKDIR /app
COPY package.json package-lock.json ./
RUN npm ci --omit=dev --no-audit --no-fund

FROM node:24.11.1-alpine3.22
WORKDIR /app
COPY --from=deps /app/node_modules ./node_modules
COPY --from=build /app/dist ./dist
COPY package.json ./
COPY migrations ./migrations
COPY scripts/start.mjs scripts/config.mjs scripts/db-migrate.mjs ./scripts/
ENV NODE_ENV=production HOST=0.0.0.0 PORT=4321 POLARIS_CONFIG=/config/polaris.config.json
USER node
EXPOSE 4321
HEALTHCHECK --interval=30s --timeout=5s --start-period=60s --retries=3 CMD wget -q -O /dev/null http://127.0.0.1:4321/healthz || exit 1
CMD ["node", "scripts/start.mjs"]
