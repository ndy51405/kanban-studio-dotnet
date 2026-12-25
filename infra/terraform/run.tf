resource "google_service_account" "run" {
  account_id   = "kanban-run"
  display_name = "Kanban Cloud Run"
}

resource "google_project_iam_member" "run_sql_client" {
  project = var.project_id
  role    = "roles/cloudsql.client"
  member  = google_service_account.run.member
}

resource "google_cloud_run_v2_service" "app" {
  name                = "kanban-studio"
  location            = var.region
  ingress             = "INGRESS_TRAFFIC_ALL"
  iap_enabled         = var.iap_enabled
  deletion_protection = true

  template {
    service_account                  = google_service_account.run.email
    timeout                          = "300s"
    max_instance_request_concurrency = 80

    scaling {
      min_instance_count = 0
      max_instance_count = 3
    }

    volumes {
      name = "cloudsql"
      cloud_sql_instance {
        instances = [
          google_sql_database_instance.main.connection_name,
          google_sql_database_instance.pg.connection_name,
        ]
      }
    }

    containers {
      # CI deploys a new image on every merge; Terraform owns everything else.
      image = "${var.region}-docker.pkg.dev/${var.project_id}/kanban/kanban-studio:latest"

      ports {
        name           = "http1"
        container_port = 8000
      }

      resources {
        limits = {
          cpu    = "1"
          memory = "512Mi"
        }
        cpu_idle          = true
        startup_cpu_boost = true
      }

      env {
        name  = "ASPNETCORE_ENVIRONMENT"
        value = "Production"
      }

      dynamic "env" {
        for_each = {
          ConnectionStrings__Default = "kanban-db-conn"
          GEMINI_API_KEY             = "gemini-api-key"
          Jwt__SigningKey            = "jwt-signing-key"
        }
        content {
          name = env.key
          value_source {
            secret_key_ref {
              secret = google_secret_manager_secret.app[env.value].secret_id
              # Pinned so that adding a kanban-db-conn version does not switch databases on the next cold start.
              version = env.key == "ConnectionStrings__Default" ? var.db_conn_version : "latest"
            }
          }
        }
      }

      volume_mounts {
        name       = "cloudsql"
        mount_path = "/cloudsql"
      }

      startup_probe {
        failure_threshold = 1
        period_seconds    = 240
        timeout_seconds   = 240
        tcp_socket {
          port = 8000
        }
      }
    }
  }

  # A new revision reads the secrets at startup, so the read access must exist first.
  depends_on = [google_secret_manager_secret_iam_member.run_reads]

  lifecycle {
    ignore_changes = [
      template[0].containers[0].image,
      client,
      client_version,
    ]
  }
}
