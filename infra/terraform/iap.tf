data "google_project" "this" {}

# IAP is optional (var.iap_enabled). With it off the site is public and the app's own JWT sign-in protects
# the data; with it on only var.iap_members get through.

# IAP itself calls Cloud Run, so its service agent needs run.invoker.
resource "google_cloud_run_v2_service_iam_member" "iap_invoker" {
  count    = var.iap_enabled ? 1 : 0
  name     = google_cloud_run_v2_service.app.name
  location = var.region
  role     = "roles/run.invoker"
  member   = "serviceAccount:service-${data.google_project.this.number}@gcp-sa-iap.iam.gserviceaccount.com"
}

# Who may pass IAP. The custom OAuth client (needed because the project has no organization)
# is set with `gcloud iap settings set` and is deliberately not managed here: it holds a client secret.
resource "google_iap_web_cloud_run_service_iam_member" "access" {
  for_each               = var.iap_enabled ? toset(var.iap_members) : toset([])
  project                = var.project_id
  location               = var.region
  cloud_run_service_name = google_cloud_run_v2_service.app.name
  role                   = "roles/iap.httpsResourceAccessor"
  member                 = each.value
}

# Without IAP anyone may call the service.
resource "google_cloud_run_v2_service_iam_member" "public_invoker" {
  count    = var.iap_enabled ? 0 : 1
  name     = google_cloud_run_v2_service.app.name
  location = var.region
  role     = "roles/run.invoker"
  member   = "allUsers"
}
