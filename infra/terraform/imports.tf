# jwt-signing-key is created by hand together with its value (docs/DEPLOY_GCP_LOG.md, 第 9 段), so the
# value never passes through Terraform. This block adopts the secret; after that apply it is a no-op.
import {
  to = google_secret_manager_secret.app["jwt-signing-key"]
  id = "projects/${var.project_id}/secrets/jwt-signing-key"
}
