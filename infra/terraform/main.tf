terraform {
  required_version = ">= 1.5"
}

# ZipCloud infra scaffold.
# TODO: add a provider (RunPod / Vast.ai / cloud GPU) and a GPU machine
# resource with 64 GB RAM, RTX 4090 24 GB, 1 TB NVMe, Ubuntu 24.04.
#
# This file intentionally defines no resources yet, so `terraform plan`
# does nothing until the provider is chosen.
