export type ThemeMode = 'dark' | 'light' | 'system';
export type ConnectionMode = 'live' | 'demo';
export type MachineStatus = 'running' | 'starting' | 'stopping' | 'idle' | 'offline';
export type JobStatus = 'queued' | 'running' | 'completed' | 'failed' | 'cancelled';
export type JobKind = 'unreal' | 'training' | 'build' | 'render';

export interface MachineProfile {
  id: string;
  name: string;
  tagline: string;
  gpu: string;
  vramGb: number;
  cpu: string;
  ramGb: number;
  storageGb: number;
  hourlyRate: number;
  region: string;
  badge?: string;
  available: boolean;
}

export type UtilizationSource = 'demo' | 'measured' | 'unavailable';

export interface Utilization {
  gpu: number;
  cpu: number;
  ram: number;
  source: UtilizationSource;
}

export interface Machine {
  id: string;
  name: string;
  profileId: string;
  status: MachineStatus;
  region: string;
  gpu: string;
  vramGb: number;
  cpu: string;
  ramGb: number;
  storageGb: number;
  hourlyRate: number;
  startedAt?: string;
  statusChangedAt: string;
  utilization: Utilization;
}

export interface Job {
  id: string;
  name: string;
  kind: JobKind;
  profileId: string;
  machineId?: string;
  status: JobStatus;
  progress: number;
  queuedAt: string;
  startedAt?: string;
  finishedAt?: string;
  cost: number;
  resultJson?: string;
}

export interface DailyUsage {
  date: string;
  label: string;
  hours: number;
  cost: number;
  jobs: number;
}

export interface Health {
  service: string;
  status: string;
  version: string;
}

export interface ProviderStatus {
  name: string;
  available: boolean;
  configured: boolean;
  lastCheckedAt?: string;
  lastError?: string;
  consecutiveFailures: number;
}

export interface ControlJob {
  id: string;
  name: string;
  kind: JobKind;
  profileId: string;
  allocationId?: string;
  status: JobStatus;
  progress: number;
  queuedAt: string;
  startedAt?: string;
  finishedAt?: string;
  cost: number;
  lastError?: string;
  resultJson?: string;
}

export interface ControlMachine {
  id: string;
  profileId: string;
  name: string;
  status: string;
  provider: string;
  providerInstanceId?: string;
  region: string;
  gpu: string;
  vramGb: number;
  cpu: string;
  ramGb: number;
  storageGb: number;
  hourlyRate: number;
  createdAt: string;
  startedAt?: string;
  stoppedAt?: string;
  lastError?: string;
}

export interface NewJobRequest {
  name: string;
  kind: JobKind;
  profileId: string;
}

export interface ComputePool {
  id: string;
  kind: string;
  unit: string;
  backend: string;
  source: string;
  physicalSource: string;
  totalUnits: number;
  availableUnits: number;
  available: boolean;
  workloads: string[];
  frameworkAdapters: string[];
  detail: string;
}

export interface ComputeMemoryPool {
  id: string;
  domain: string;
  source: string;
  totalBytes: number;
  availableBytes: number;
  available: boolean;
  virtualized: boolean;
  detail: string;
}

export interface ComputeFrameworkAdapter {
  id: string;
  status: string;
  detail: string;
}

export interface ComputeCapacity {
  schema: string;
  generatedAt: string;
  source: string;
  avantSchema: string;
  logicalCores: number;
  hostMemoryTotalBytes: number;
  hostMemoryAvailableBytes: number;
  computePools: ComputePool[];
  memoryPools: ComputeMemoryPool[];
  frameworkAdapters: ComputeFrameworkAdapter[];
  workloads: string[];
  distributedExecution: boolean;
  reservations: boolean;
  cancellation: boolean;
  telemetry: string;
  limitations: string[];
}

export type ComputePlanStatus = 'feasible' | 'rejected';

export interface ComputePlan {
  id: string;
  name: string;
  workload: string;
  framework: string;
  cpuCores: number;
  memoryMb: number;
  acceleratorUnits: number;
  gpuCount: number;
  vramMb: number;
  status: ComputePlanStatus;
  reasons: string[];
  planJson: string;
  createdAt: string;
}

export interface NewComputePlanRequest {
  name: string;
  workload: string;
  framework: string;
  cpuCores: number;
  memoryMb: number;
  acceleratorUnits: number;
  gpuCount: number;
  vramMb: number;
}

export interface Toast {
  id: number;
  tone: 'success' | 'info' | 'error';
  title: string;
  message?: string;
}

export const JOB_KIND_META: Record<JobKind, { label: string; icon: string }> = {
  unreal: { label: 'Unreal Engine', icon: 'layers' },
  training: { label: 'AI training', icon: 'chip' },
  build: { label: 'Build', icon: 'package' },
  render: { label: 'Render', icon: 'activity' },
};
