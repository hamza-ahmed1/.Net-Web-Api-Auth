# LMS backend on AWS

This repository is the ASP.NET Core 8 API for the LMS portal. The demo AWS stack runs the API and SQL Server Express on one EC2 instance. CloudFront provides HTTPS. SQL Server is not reachable from the internet.

Terraform lives in [`infra/`](infra/). GitHub Actions builds and deploys the app. The workflow does **not** run `terraform apply` or `terraform destroy`.

## First-time setup

1. Install [Terraform 1.10.5](https://releases.hashicorp.com/terraform/1.10.5/) and the AWS CLI.
2. Confirm the `lms` profile works:

   ```powershell
   aws sts get-caller-identity --profile lms
   ```

3. Copy the example variables and set the budget alert emails:

   ```powershell
   cd infra
   copy terraform.tfvars.example terraform.tfvars
   ```

   Edit `terraform.tfvars`. Do not commit that file.

4. If this AWS account already has a GitHub OIDC provider for `token.actions.githubusercontent.com`, set `create_github_oidc_provider = false` in `terraform.tfvars`.

5. Review the plan. Do not apply until you intend to create paid resources:

   ```powershell
   terraform init
   terraform fmt -recursive
   terraform validate
   terraform plan
   ```

6. After you approve the plan, apply it yourself:

   ```powershell
   terraform apply
   ```

7. In the GitHub repository, add these **Actions variables** from the Terraform outputs:

   - `AWS_ROLE_ARN` = `github_deploy_role_arn`
   - `AWS_REGION` = `aws_region`
   - `ECR_REPOSITORY` = `ecr_repository_url`
   - `EC2_INSTANCE_ID` = `ec2_instance_id`

8. Push to `master`, or run the **Build and deploy backend** workflow. The first image push is required before `/health` can succeed.

9. Point the Vercel frontend `NEXT_PUBLIC_API_BASE_URL` at the `cloudfront_url` output. CORS already allows `https://lms-tcf.vercel.app`.

Read the seeded admin password from SSM when you need it. Do not paste it into chat, tickets, or git:

```powershell
aws ssm get-parameter --name /lms-backend/admin-password --with-decryption --profile lms --region us-east-1 --query Parameter.Value --output text
```

## Deploy

Normal deploys happen on push to `master`:

1. GitHub Actions restores and builds the API.
2. The workflow assumes the IAM role through OIDC. No long-lived AWS keys are stored in GitHub.
3. The image is pushed to ECR with the commit SHA and `latest`.
4. SSM Run Command runs `/opt/lms/deploy.sh <sha>` on the instance.

The API applies EF Core migrations automatically on startup.

## Rollback

Redeploy a previous image tag. Use a commit SHA that was already pushed to ECR:

```powershell
aws ssm send-command `
  --instance-ids <instance-id> `
  --document-name AWS-RunShellScript `
  --parameters commands="/opt/lms/deploy.sh <previous-commit-sha>" `
  --profile lms `
  --region us-east-1
```

Then confirm `https://<cloudfront-domain>/health` returns `{"status":"ok"}`.

## Database migration

The container runs `Database.Migrate()` when the API starts. A normal deploy is enough for pending migrations.

If a migration fails, check the API logs:

```powershell
aws logs tail /lms-backend/api --follow --profile lms --region us-east-1
```

To apply migrations by hand, open an SSM session on the instance and run the API image with the same environment, or use `dotnet ef` from a machine that can reach SQL Server through that session. SQL Server listens only on the Docker network.

## State backup

Terraform state is local. `infra/terraform.tfstate` contains generated secrets. Keep a private copy after every apply:

```powershell
copy infra\terraform.tfstate infra\terraform.tfstate.backup
```

Store the backup somewhere private. Never commit `*.tfstate`, `*.tfvars`, or `.env`.

## Teardown

Teardown deletes the demo stack, including the database volume on the instance. Run it only when you intend to destroy the environment:

```powershell
cd infra
terraform destroy
```

## Health check

`GET /health` is public. It returns HTTP 200 when the API can reach SQL Server, and HTTP 503 otherwise.
