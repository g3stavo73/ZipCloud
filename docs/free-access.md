# Free access and real infrastructure costs

**Status:** product policy draft for 0.5.0. It does not promise unlimited free hardware.

## 1. What "free" means

ZipCloud is designed to be free to use as an **AI-native coordination and planning layer**:

- reading the measured fabric;
- submitting and storing planning decisions;
- inspecting compatibility, reasons and limitations;
- using the dashboard and API contracts.

These actions consume little compute and should not be metered per request. They are the part of
the product that can be free at any scale.

Physical execution is different. A CPU core, a GPU, RAM, VRAM, storage and network transfer have
a real supplier cost. A free product must name that cost and bound who pays it. "Free" must never
mean "invent a GPU" or "run unbounded workloads on someone else's bill".

## 2. Cost model

For a workload, the minimum cost model is:

```text
cost =
    accelerator_hours × accelerator_hourly_rate
  + cpu_hours × cpu_hourly_rate
  + memory_gb_hours × memory_hourly_rate
  + storage_gb_month × storage_rate
  + egress_gb × egress_rate
  + control_plane_and_support
```

The platform should store measured intervals, not estimates. The existing `UsageCalculator`
already sums allocation intervals; the next step is an immutable usage ledger tied to provider
invoices.

## 3. Sustainable free-access patterns

### 3.1 Free planning, paid physics

Fabric and planning stay free. Execution is admitted only when a backend and a budget exist.
This is the cleanest boundary and the one implemented today.

### 3.2 Sponsored pools

A sponsor funds a fixed pool of CPU/GPU hours. The pool has:

- a hard budget cap;
- a per-tenant quota;
- an expiry;
- a queue and fair-share policy;
- a public status page showing remaining capacity.

When the pool is empty, requests are rejected or queued. The platform never silently overspends.

### 3.3 Bring your own provider credentials

A tenant can connect their own RunPod, Lambda or on-prem credentials. ZipCloud provides the
control plane, planning and console; the tenant pays the provider directly. This keeps the free
tier honest because the physical bill has an owner.

### 3.4 Preemptible capacity and checkpointing

Spot/preemptible capacity is cheaper but can disappear. It is only safe when:

- workloads checkpoint;
- the planner marks the capacity as preemptible;
- the UI explains the risk;
- restart is measured and bounded.

### 3.5 Scale to zero and storage lifecycle

Idle machines are the largest silent cost. The platform should:

- stop idle development machines;
- expire unused datasets and checkpoints by policy;
- keep model/artifact caches close to compute;
- report storage cost separately from compute cost.

### 3.6 Shared caches, not shared secrets

Model weights, datasets and build artifacts can be cached and reused. Tenant secrets, private
datasets and generated outputs cannot. Cache sharing needs explicit tenant policy and encryption.

### 3.7 Transparent sponsorship

If a pool is sponsored, the UI must say who funds it, what the cap is and when it expires. Hidden
subsidy creates the same failure mode as hidden capacity: users cannot reason about the system.

## 4. Abuse controls required before a free execution tier

- per-tenant and per-IP rate limits;
- maximum request size and maximum runtime;
- concurrency caps;
- identity verification for execution, not just sign-in;
- anomaly detection for crypto mining, network abuse and credential probing;
- a kill switch for a sponsored pool;
- audit logs for every admission decision.

A free planning endpoint can be generous. A free execution endpoint cannot be unbounded.

## 5. What is free in this release

| Action                                 | Cost boundary                          |
| -------------------------------------- | -------------------------------------- |
| `GET /compute/contracts`               | Free; static metadata                  |
| `GET /compute/capacity`                | Free; one bounded AvanT probe          |
| `POST /compute/plans`                  | Free; bounded validation and planning  |
| `GET /compute/plans`                   | Free; tenant-scoped history            |
| CPU execution through `JobExecutor`    | Requires a host and an operator        |
| GPU execution                          | Not available                          |
| Storage, egress, provider provisioning | Not included in the free planning tier |

## 6. Metrics that keep the policy honest

- sponsored budget remaining and burn rate;
- cost per admitted plan and per executed workload;
- idle machine hours and storage cost;
- queue wait time and rejection reasons;
- percentage of requests rejected for missing backend, quota or budget;
- provider invoice versus measured usage variance.

The policy is working when a user can answer: **what will this cost, who pays, and what happens
when the budget is gone?**
