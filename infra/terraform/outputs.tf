output "service_url" {
  value = google_cloud_run_v2_service.app.uri
}

output "image_repository" {
  value = "${var.region}-docker.pkg.dev/${var.project_id}/${google_artifact_registry_repository.kanban.repository_id}/kanban-studio"
}

# These two must match WIF_PROVIDER and DEPLOY_SA in .github/workflows/ci-cd.yml.
output "wif_provider" {
  value = google_iam_workload_identity_pool_provider.github.name
}

output "deployer_service_account" {
  value = google_service_account.deployer.email
}
