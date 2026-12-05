export interface UsageRingProps {
  value: number;
  label?: string;
  caption?: string;
  size?: number;
  stroke?: number;
  accent?: string;
  trackColor?: string;
}

export function UsageRing({
  value,
  label = "Utilization",
  caption,
  size = 96,
  stroke = 8,
  accent = "var(--zc-accent, #b8f04a)",
  trackColor = "var(--zc-track, rgba(255, 255, 255, 0.09))",
}: UsageRingProps) {
  const clamped = Math.min(100, Math.max(0, value));
  const radius = (size - stroke) / 2;
  const circumference = 2 * Math.PI * radius;
  const dash = (clamped / 100) * circumference;

  return (
    <div
      className="zc-ring"
      style={{ width: size, height: size, color: accent }}
      role="img"
      aria-label={`${label}: ${Math.round(clamped)}%${caption ? ` (${caption})` : ""}`}
    >
      <svg viewBox={`0 0 ${size} ${size}`} width={size} height={size}>
        <circle
          cx={size / 2}
          cy={size / 2}
          r={radius}
          fill="none"
          stroke={trackColor}
          strokeWidth={stroke}
        />
        <circle
          className="zc-ring__value"
          cx={size / 2}
          cy={size / 2}
          r={radius}
          fill="none"
          stroke="currentColor"
          strokeWidth={stroke}
          strokeLinecap="round"
          strokeDasharray={`${dash} ${circumference - dash}`}
          transform={`rotate(-90 ${size / 2} ${size / 2})`}
        />
      </svg>
      <div className="zc-ring__text">
        <strong>{Math.round(clamped)}%</strong>
        {caption && <span>{caption}</span>}
      </div>
    </div>
  );
}
