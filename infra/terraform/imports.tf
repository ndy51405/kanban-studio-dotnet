# jwt-signing-key is created by hand together with its value (docs/DEPLOY_GCP_LOG.md, 第 9 段), so the
# value never passes through Terraform. This block adopts the secret; after that apply it is a no-op.
import {
  to = google_secret_manager_secret.app["jwt-signing-key"]
  id = "projects/${var.project_id}/secrets/jwt-signing-key"
}

# The kanban user on kanban-pg was created with gcloud (docs/DB_MIGRATION_PLAN.md, A4), so its password
# never passes through Terraform. This block adopts the user; after that apply it is a no-op.
import {
  to = google_sql_user.pg_kanban
  id = "${var.project_id}/kanban-pg/kanban"
}
