resource "google_artifact_registry_repository" "kanban" {
  location      = var.region
  repository_id = "kanban"
  format        = "DOCKER"

  # Every merge to main pushes an image tagged with the commit SHA; keep the newest 10.
  cleanup_policy_dry_run = false

  cleanup_policies {
    id     = "keep-latest-10"
    action = "KEEP"
    most_recent_versions {
      keep_count = 10
    }
  }

  cleanup_policies {
    id     = "delete-rest"
    action = "DELETE"
    condition {
      tag_state = "ANY"
    }
  }
}
