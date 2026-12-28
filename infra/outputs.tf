output "cloudfront_url" {
  description = "HTTPS URL of the demo API."
  value       = "https://${aws_cloudfront_distribution.api.domain_name}"
}

output "health_url" {
  description = "Public health check URL."
  value       = "https://${aws_cloudfront_distribution.api.domain_name}/health"
}

output "ecr_repository_url" {
  description = "ECR repository the GitHub workflow pushes to."
  value       = aws_ecr_repository.api.repository_url
}

output "ec2_instance_id" {
  description = "Instance ID used by the GitHub deploy workflow."
  value       = aws_instance.api.id
}

output "github_deploy_role_arn" {
  description = "IAM role assumed by GitHub Actions through OIDC."
  value       = aws_iam_role.github.arn
}

output "aws_region" {
  description = "Region of the demo stack."
  value       = var.aws_region
}

output "admin_username_ssm" {
  description = "SSM parameter that stores the seeded admin username."
  value       = aws_ssm_parameter.admin_username.name
}

output "admin_password_ssm" {
  description = "SSM parameter that stores the seeded admin password. Read it with the AWS CLI; do not print it in CI."
  value       = aws_ssm_parameter.admin_password.name
}
