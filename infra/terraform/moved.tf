# The IAP invoker binding became conditional (count) when IAP was made optional.
moved {
  from = google_cloud_run_v2_service_iam_member.iap_invoker
  to   = google_cloud_run_v2_service_iam_member.iap_invoker[0]
}
