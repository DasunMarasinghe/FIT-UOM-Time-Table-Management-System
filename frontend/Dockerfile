# Website image: builds the React app and serves it with nginx, which also
# forwards /api/... to the API. Build from the frontend folder:
#   docker build -t timetable-web frontend
# API_UPSTREAM sets where the API is (default http://api:8080, the Compose service).

# ---------- build ----------
FROM node:24-alpine AS build
WORKDIR /app

COPY package.json package-lock.json ./
RUN npm ci

COPY . .
RUN npm run build

# ---------- serve ----------
FROM nginx:1.29-alpine AS runtime

# nginx fills ${API_UPSTREAM} and ${KEYCLOAK_URL} into this template when the container starts.
COPY nginx.conf.template /etc/nginx/templates/default.conf.template
COPY --from=build /app/dist /usr/share/nginx/html

ENV API_UPSTREAM=http://api:8080
ENV DEV_TUNNEL_HOST=""
# Keycloak's address as the browser sees it; the page may call it to sign in. 'self' = none.
ENV KEYCLOAK_URL='self'
EXPOSE 80
