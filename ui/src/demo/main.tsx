import type { ReactNode } from "react";
import { createRoot } from "react-dom/client";
import { Sparkline } from "../components/Sparkline";
import { UsageRing } from "../components/UsageRing";
import "../widgets.css";

const days = [
  "Nov 22",
  "Nov 24",
  "Nov 26",
  "Nov 28",
  "Nov 30",
  "Dec 2",
  "Dec 4",
];
const spend = [4.2, 6.8, 3.1, 9.4, 7.6, 11.2, 8.9];
const hours = [2, 5, 1, 7, 4, 9, 6];

function mount(id: string, node: ReactNode) {
  const host = document.getElementById(id);
  if (host) createRoot(host).render(node);
}

mount(
  "spend",
  <Sparkline
    points={spend}
    labels={days}
    prefix="$"
    decimals={2}
    height={160}
  />,
);
mount(
  "hours",
  <Sparkline
    points={hours}
    labels={days}
    suffix="h"
    height={150}
    accent="#7aa2ff"
  />,
);
mount("ring-gpu", <UsageRing value={78} caption="GPU" size={112} />);
mount(
  "ring-cpu",
  <UsageRing value={46} caption="CPU" size={112} accent="#7aa2ff" />,
);
