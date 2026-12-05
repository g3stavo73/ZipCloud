import { createRoot, type Root } from "react-dom/client";
import { Sparkline, type SparklineProps } from "./components/Sparkline";
import { UsageRing, type UsageRingProps } from "./components/UsageRing";
import styles from "./widgets.css?inline";

export { Sparkline, type SparklineProps } from "./components/Sparkline";
export { UsageRing, type UsageRingProps } from "./components/UsageRing";

const readNumber = (
  element: HTMLElement,
  name: string,
  fallback: number,
): number => {
  const raw = element.getAttribute(name);
  if (raw === null) return fallback;
  const value = Number(raw);
  return Number.isFinite(value) ? value : fallback;
};

const readJson = <T,>(element: HTMLElement, name: string, fallback: T): T => {
  const raw = element.getAttribute(name);
  if (!raw) return fallback;
  try {
    return JSON.parse(raw) as T;
  } catch {
    return fallback;
  }
};

const readText = (
  element: HTMLElement,
  name: string,
  fallback: string,
): string => element.getAttribute(name) ?? fallback;

const HTMLElementBase: typeof HTMLElement =
  typeof HTMLElement === "undefined"
    ? (class {} as unknown as typeof HTMLElement)
    : HTMLElement;

abstract class WidgetElement extends HTMLElementBase {
  private readonly mount: HTMLDivElement;
  protected root: Root | null = null;

  constructor() {
    super();
    const shadow = this.attachShadow({ mode: "open" });
    const style = document.createElement("style");
    style.textContent = styles;
    this.mount = document.createElement("div");
    shadow.append(style, this.mount);
  }

  connectedCallback(): void {
    this.root ??= createRoot(this.mount);
    this.update();
  }

  disconnectedCallback(): void {
    this.root?.unmount();
    this.root = null;
  }

  attributeChangedCallback(): void {
    if (this.root) this.update();
  }

  protected update(): void {
    // Implemented by each widget.
  }
}

class SparklineElement extends WidgetElement {
  static readonly observedAttributes = [
    "points",
    "labels",
    "height",
    "accent",
    "prefix",
    "suffix",
    "decimals",
    "aria-label",
  ];

  protected override update(): void {
    const props: SparklineProps = {
      points: readJson<number[]>(this, "points", []),
      labels: readJson<string[]>(this, "labels", []),
      height: readNumber(this, "height", 132),
      accent: readText(this, "accent", "var(--zc-accent, #b8f04a)"),
      prefix: readText(this, "prefix", ""),
      suffix: readText(this, "suffix", ""),
      decimals: readNumber(this, "decimals", 0),
      ariaLabel: readText(this, "aria-label", "Trend chart"),
    };
    this.root?.render(<Sparkline {...props} />);
  }
}

class UsageRingElement extends WidgetElement {
  static readonly observedAttributes = [
    "value",
    "label",
    "caption",
    "size",
    "stroke",
    "accent",
  ];

  protected override update(): void {
    const props: UsageRingProps = {
      value: readNumber(this, "value", 0),
      label: readText(this, "label", "Utilization"),
      caption: readText(this, "caption", ""),
      size: readNumber(this, "size", 96),
      stroke: readNumber(this, "stroke", 8),
      accent: readText(this, "accent", "var(--zc-accent, #b8f04a)"),
    };
    this.root?.render(<UsageRing {...props} />);
  }
}

export function registerZipCloudElements(): void {
  if (typeof window === "undefined" || !("customElements" in window)) return;
  if (!customElements.get("zipcloud-sparkline")) {
    customElements.define("zipcloud-sparkline", SparklineElement);
  }
  if (!customElements.get("zipcloud-usage-ring")) {
    customElements.define("zipcloud-usage-ring", UsageRingElement);
  }
}

registerZipCloudElements();
