import { useId, useMemo, useState } from "react";

export interface SparklineProps {
  points: number[];
  labels?: string[];
  height?: number;
  accent?: string;
  formatValue?: (value: number) => string;
  prefix?: string;
  suffix?: string;
  decimals?: number;
  ariaLabel?: string;
}

const WIDTH = 320;
const PAD_X = 10;
const PAD_TOP = 12;
const PAD_BOTTOM = 22;

function buildPath(
  points: number[],
  height: number,
): { line: string; area: string } {
  const innerWidth = WIDTH - PAD_X * 2;
  const innerHeight = height - PAD_TOP - PAD_BOTTOM;
  const min = Math.min(...points);
  const max = Math.max(...points);
  const span = max - min || 1;
  const step = points.length > 1 ? innerWidth / (points.length - 1) : 0;

  const coords = points.map((value, index) => {
    const x = PAD_X + index * step;
    const y = PAD_TOP + innerHeight - ((value - min) / span) * innerHeight;
    return [x, y] as const;
  });

  const line = coords
    .map(
      ([x, y], index) =>
        `${index === 0 ? "M" : "L"}${x.toFixed(2)} ${y.toFixed(2)}`,
    )
    .join(" ");
  const baseline = PAD_TOP + innerHeight;
  const area = `${line} L${(PAD_X + innerWidth).toFixed(2)} ${baseline} L${PAD_X} ${baseline} Z`;

  return { line, area };
}

export function Sparkline({
  points,
  labels = [],
  height = 132,
  accent = "var(--zc-accent, #b8f04a)",
  formatValue,
  prefix = "",
  suffix = "",
  decimals = 0,
  ariaLabel = "Trend chart",
}: SparklineProps) {
  const renderValue =
    formatValue ??
    ((value: number) => `${prefix}${value.toFixed(decimals)}${suffix}`);
  const gradientId = useId().replace(/[^a-zA-Z0-9_-]/g, "");
  const [hovered, setHovered] = useState<number | null>(null);
  const safePoints = points.length > 1 ? points : [0, 0];
  const { line, area } = useMemo(
    () => buildPath(safePoints, height),
    [safePoints, height],
  );

  const innerWidth = WIDTH - PAD_X * 2;
  const step = safePoints.length > 1 ? innerWidth / (safePoints.length - 1) : 0;
  const min = Math.min(...safePoints);
  const max = Math.max(...safePoints);
  const span = max - min || 1;
  const innerHeight = height - PAD_TOP - PAD_BOTTOM;

  const hoveredIndex = hovered ?? null;
  const hoveredX = hoveredIndex === null ? 0 : PAD_X + hoveredIndex * step;
  const hoveredY =
    hoveredIndex === null
      ? 0
      : PAD_TOP +
        innerHeight -
        ((safePoints[hoveredIndex] - min) / span) * innerHeight;

  return (
    <div
      className="zc-sparkline"
      style={{ height }}
      onPointerLeave={() => setHovered(null)}
      onPointerMove={(event) => {
        const rect = event.currentTarget.getBoundingClientRect();
        const ratio = (event.clientX - rect.left) / rect.width;
        const index = Math.round(ratio * (safePoints.length - 1));
        setHovered(Math.min(safePoints.length - 1, Math.max(0, index)));
      }}
    >
      <svg
        viewBox={`0 0 ${WIDTH} ${height}`}
        preserveAspectRatio="none"
        role="img"
        aria-label={ariaLabel}
        style={{ color: accent }}
      >
        <defs>
          <linearGradient id={gradientId} x1="0" y1="0" x2="0" y2="1">
            <stop offset="0%" stopColor="currentColor" stopOpacity="0.34" />
            <stop offset="100%" stopColor="currentColor" stopOpacity="0" />
          </linearGradient>
        </defs>
        {[0.25, 0.5, 0.75].map((fraction) => (
          <line
            key={fraction}
            x1={PAD_X}
            x2={WIDTH - PAD_X}
            y1={PAD_TOP + innerHeight * fraction}
            y2={PAD_TOP + innerHeight * fraction}
            stroke="currentColor"
            strokeOpacity="0.08"
            strokeDasharray="3 5"
          />
        ))}
        <path d={area} fill={`url(#${gradientId})`} />
        <path
          d={line}
          fill="none"
          stroke="currentColor"
          strokeWidth="2.25"
          strokeLinecap="round"
          strokeLinejoin="round"
          vectorEffect="non-scaling-stroke"
        />
        {hoveredIndex !== null && (
          <g>
            <line
              x1={hoveredX}
              x2={hoveredX}
              y1={PAD_TOP}
              y2={height - PAD_BOTTOM}
              stroke="currentColor"
              strokeOpacity="0.35"
              strokeDasharray="2 4"
            />
            <circle cx={hoveredX} cy={hoveredY} r="4.5" fill="currentColor" />
          </g>
        )}
      </svg>

      {hoveredIndex !== null && (
        <div
          className="zc-sparkline__tooltip"
          style={{ left: `${(hoveredX / WIDTH) * 100}%` }}
          role="status"
        >
          {labels[hoveredIndex] && <span>{labels[hoveredIndex]}</span>}
          <strong>{renderValue(safePoints[hoveredIndex])}</strong>
        </div>
      )}

      {labels.length > 0 && (
        <div className="zc-sparkline__labels" aria-hidden="true">
          <span>{labels[0]}</span>
          {labels.length > 2 && (
            <span>{labels[Math.floor(labels.length / 2)]}</span>
          )}
          <span>{labels[labels.length - 1]}</span>
        </div>
      )}
    </div>
  );
}
