variable "project_id" {
  type    = string
  default = "kanban-prod-517109"
}

variable "region" {
  type    = string
  default = "asia-east1"
}

variable "github_repo" {
  description = "owner/name of the repository whose main branch may deploy."
  type        = string
  default     = "ndy51405/kanban-studio-dotnet"
}

variable "iap_enabled" {
  description = "Put Identity-Aware Proxy in front of the service. Off: the site is public and only the app's sign-in protects it."
  type        = bool
  default     = false
}

variable "iap_members" {
  description = "Who may open the site through IAP when iap_enabled, e.g. [\"user:someone@gmail.com\"]. Set in terraform.tfvars, which is not committed."
  type        = list(string)
  default     = []
}

variable "db_conn_version" {
  description = "Version of the kanban-db-conn secret the service uses. Changing it switches databases."
  type        = string
  default     = "2"
}
