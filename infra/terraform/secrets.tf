# Only the secret containers are managed here. Their values (versions) are added by hand
# with `gcloud secrets versions add`, so no secret value ever enters Terraform state.
locals {
  secrets = ["kanban-db-conn", "gemini-api-key", "kanban-initial-password", "jwt-signing-key"]
}

resource "google_secret_manager_secret" "app" {
  for_each  = toset(local.secrets)
  secret_id = each.value

  replication {
    auto {}
  }
}

resource "google_secret_manager_secret_iam_member" "run_reads" {
  for_each  = google_secret_manager_secret.app
  secret_id = each.value.id
  role      = "roles/secretmanager.secretAccessor"
  member    = google_service_account.run.member
}
