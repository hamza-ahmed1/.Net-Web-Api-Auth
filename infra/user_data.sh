#!/bin/bash
set -euxo pipefail

dnf update -y
dnf install -y docker nginx awscli
systemctl enable --now docker
systemctl enable --now nginx

mkdir -p /usr/local/lib/docker/cli-plugins /opt/lms /var/lib/lms/sql /var/lib/lms/keys /var/lib/lms/uploads
chown -R 10001:0 /var/lib/lms/sql
chown -R 1654:0 /var/lib/lms/keys /var/lib/lms/uploads
chmod -R u+rwX /var/lib/lms/sql /var/lib/lms/keys /var/lib/lms/uploads
curl -fsSL "https://github.com/docker/compose/releases/download/v2.32.4/docker-compose-linux-x86_64" -o /usr/local/lib/docker/cli-plugins/docker-compose
chmod +x /usr/local/lib/docker/cli-plugins/docker-compose

cat >/etc/nginx/conf.d/lms-api.conf <<'NGINX'
server {
    listen 80 default_server;
    server_name _;
    client_max_body_size 4m;

    location / {
        proxy_pass http://127.0.0.1:8080;
        proxy_http_version 1.1;
        proxy_set_header Host $host;
        proxy_set_header X-Forwarded-For $proxy_add_x_forwarded_for;
        proxy_set_header X-Forwarded-Proto https;
        proxy_set_header Upgrade $http_upgrade;
        proxy_set_header Connection "upgrade";
        proxy_read_timeout 60s;
    }
}
NGINX

rm -f /etc/nginx/conf.d/default.conf || true
nginx -t
systemctl reload nginx

cat >/opt/lms/deploy.sh <<'DEPLOY'
#!/bin/bash
set -euo pipefail

AWS_REGION="${aws_region}"
PROJECT_NAME="${project_name}"
ECR_REPOSITORY="${ecr_repository}"
LOG_GROUP="${log_group}"
SSM_PREFIX="${ssm_prefix}"
FRONTEND_ORIGIN="${frontend_origin}"
IMAGE_TAG="$${1:-latest}"

SQL_PASSWORD=$(aws ssm get-parameter --name "$SSM_PREFIX/sql-password" --with-decryption --query Parameter.Value --output text --region "$AWS_REGION")
JWT_KEY=$(aws ssm get-parameter --name "$SSM_PREFIX/jwt-key" --with-decryption --query Parameter.Value --output text --region "$AWS_REGION")
ADMIN_PASSWORD=$(aws ssm get-parameter --name "$SSM_PREFIX/admin-password" --with-decryption --query Parameter.Value --output text --region "$AWS_REGION")
ADMIN_USERNAME=$(aws ssm get-parameter --name "$SSM_PREFIX/admin-username" --query Parameter.Value --output text --region "$AWS_REGION")

ACCOUNT_ID=$(aws sts get-caller-identity --query Account --output text)
aws ecr get-login-password --region "$AWS_REGION" | docker login --username AWS --password-stdin "$ACCOUNT_ID.dkr.ecr.$AWS_REGION.amazonaws.com"

cat >/opt/lms/.env <<EOF
SQL_PASSWORD="$SQL_PASSWORD"
JWT_KEY="$JWT_KEY"
ADMIN_PASSWORD="$ADMIN_PASSWORD"
ADMIN_USERNAME="$ADMIN_USERNAME"
FRONTEND_ORIGIN="$FRONTEND_ORIGIN"
API_IMAGE="$ECR_REPOSITORY:$IMAGE_TAG"
AWS_REGION="$AWS_REGION"
LOG_GROUP="$LOG_GROUP"
EOF
chmod 600 /opt/lms/.env

cat >/opt/lms/docker-compose.yml <<'COMPOSE'
services:
  db:
    image: mcr.microsoft.com/mssql/server:2022-latest
    environment:
      ACCEPT_EULA: "Y"
      MSSQL_PID: "Express"
      MSSQL_SA_PASSWORD: $${SQL_PASSWORD}
      MSSQL_MEMORY_LIMIT_MB: "1024"
    volumes:
      - /var/lib/lms/sql:/var/opt/mssql
    expose:
      - "1433"
    restart: unless-stopped
    healthcheck:
      test: ["CMD-SHELL", "/opt/mssql-tools18/bin/sqlcmd -S localhost -U sa -P \"$$$$MSSQL_SA_PASSWORD\" -C -Q 'SELECT 1' || exit 1"]
      interval: 10s
      timeout: 5s
      retries: 12
      start_period: 30s

  api:
    image: $${API_IMAGE}
    ports:
      - "127.0.0.1:8080:8080"
    environment:
      ASPNETCORE_ENVIRONMENT: Production
      ConnectionStrings__DefaultConnection: Server=db,1433;Database=LmsPortal;User Id=sa;Password=$${SQL_PASSWORD};TrustServerCertificate=True
      Jwt__Key: $${JWT_KEY}
      Jwt__Issuer: TcfCampus
      Jwt__Audience: TcfCampusClients
      Cors__AllowedOrigins__0: $${FRONTEND_ORIGIN}
      Cors__AllowedOrigins__1: http://localhost:3000
      App__PublicUrl: $${FRONTEND_ORIGIN}
      DataProtection__KeysPath: /keys
      Admin__UserName: $${ADMIN_USERNAME}
      Admin__Password: $${ADMIN_PASSWORD}
      Admin__Seed: "true"
    volumes:
      - /var/lib/lms/keys:/keys
      - /var/lib/lms/uploads:/app/wwwroot/uploads
    depends_on:
      db:
        condition: service_healthy
    restart: unless-stopped
    logging:
      driver: awslogs
      options:
        awslogs-group: $${LOG_GROUP}
        awslogs-region: $${AWS_REGION}
        awslogs-stream: api
COMPOSE

cd /opt/lms
chown -R 10001:0 /var/lib/lms/sql
chown -R 1654:0 /var/lib/lms/keys /var/lib/lms/uploads
docker compose --env-file /opt/lms/.env pull db || true
if docker compose --env-file /opt/lms/.env pull api; then
  docker compose --env-file /opt/lms/.env up -d
else
  echo "API image $ECR_REPOSITORY:$IMAGE_TAG is not in ECR yet. Database will start after the first image push."
  docker compose --env-file /opt/lms/.env up -d db
fi
DEPLOY

chmod 700 /opt/lms/deploy.sh
/opt/lms/deploy.sh latest || true
