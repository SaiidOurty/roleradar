# Polaris CMS for Role Radar (#152): vendor/polaris/polaris-server/Dockerfile's steps, from the repository root, plus
# Role Radar's polaris.config.json baked in (a file mounted from the repository isn't reliable on Coolify).
# Keep the steps in step with the vendor Dockerfile when Polaris is updated; PolarisDeployTests checks the base image.
#   docker build -f polaris/Dockerfile .
FROM node:24.11.1-alpine3.22 AS build
WORKDIR /app
ENV ASTRO_TELEMETRY_DISABLED=1
COPY vendor/polaris/polaris-server/package.json vendor/polaris/polaris-server/package-lock.json ./
RUN npm ci --no-audit --no-fund
COPY vendor/polaris/polaris-server/ .
RUN npm run build

FROM node:24.11.1-alpine3.22 AS deps
WORKDIR /app
COPY vendor/polaris/polaris-server/package.json vendor/polaris/polaris-server/package-lock.json ./
RUN npm ci --omit=dev --no-audit --no-fund

FROM node:24.11.1-alpine3.22
WORKDIR /app
COPY --from=deps /app/node_modules ./node_modules
COPY --from=build /app/dist ./dist
COPY vendor/polaris/polaris-server/package.json ./
COPY vendor/polaris/polaris-server/migrations ./migrations
COPY vendor/polaris/polaris-server/scripts/start.mjs vendor/polaris/polaris-server/scripts/config.mjs vendor/polaris/polaris-server/scripts/db-migrate.mjs ./scripts/
COPY polaris/polaris.config.json /config/polaris.config.json
ENV NODE_ENV=production HOST=0.0.0.0 PORT=4321 POLARIS_CONFIG=/config/polaris.config.json
USER node
EXPOSE 4321
HEALTHCHECK --interval=30s --timeout=5s --start-period=60s --retries=3 CMD wget -q -O /dev/null http://127.0.0.1:4321/healthz || exit 1
CMD ["node", "scripts/start.mjs"]
