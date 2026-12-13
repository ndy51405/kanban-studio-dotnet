terraform {
  required_version = ">= 1.6"

  required_providers {
    google = {
      source  = "hashicorp/google"
      version = "~> 7.0"
    }
  }

  # State lives in a GCS bucket created once by hand (see README.md).
  backend "gcs" {
    bucket = "kanban-prod-517109-tfstate"
    prefix = "kanban-studio"
  }
}

provider "google" {
  project = var.project_id
  region  = var.region
}
