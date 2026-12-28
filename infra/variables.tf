variable "aws_region" {
  description = "AWS region for the demo stack."
  type        = string
  default     = "us-east-1"
}

variable "aws_profile" {
  description = "Named AWS CLI profile used by Terraform."
  type        = string
  default     = "lms"
}

variable "project_name" {
  description = "Short name used for resource names and tags."
  type        = string
  default     = "lms-backend"
}

variable "instance_type" {
  description = "EC2 instance size for the demo API and SQL Server host."
  type        = string
  default     = "t3.small"
}

variable "github_org" {
  description = "GitHub owner of the backend repository."
  type        = string
  default     = "hamza-ahmed1"
}

variable "github_repo" {
  description = "GitHub repository name of the backend."
  type        = string
  default     = ".Net-Web-Api-Auth"
}

variable "github_org_id" {
  description = "Immutable GitHub owner ID used in the OIDC subject claim."
  type        = string
  default     = "106343759"
}

variable "github_repo_id" {
  description = "Immutable GitHub repository ID used in the OIDC subject claim."
  type        = string
  default     = "1325084692"
}

variable "github_branch" {
  description = "Branch allowed to assume the GitHub deploy role."
  type        = string
  default     = "master"
}

variable "create_github_oidc_provider" {
  description = "Create the GitHub OIDC provider. Set false if the account already has one."
  type        = bool
  default     = true
}

variable "frontend_origin" {
  description = "Browser origin allowed to call the API."
  type        = string
  default     = "https://lms-tcf.vercel.app"
}

variable "admin_username" {
  description = "Seeded admin login email."
  type        = string
  default     = "lms.admin@gmail.com"
}

variable "budget_limit_usd" {
  description = "Monthly budget alert threshold in USD."
  type        = number
  default     = 30
}

variable "budget_alert_emails" {
  description = "Email addresses that receive the budget alert."
  type        = list(string)
}

variable "log_retention_days" {
  description = "CloudWatch log retention for the API."
  type        = number
  default     = 7
}
