import { fireEvent, render, screen } from "@testing-library/react";
import { describe, expect, it } from "vitest";
import { Sparkline } from "./Sparkline";

describe("Sparkline", () => {
  it("renders an accessible chart with a line and area path", () => {
    const { container } = render(
      <Sparkline
        points={[1, 4, 2, 8]}
        labels={["Mon", "Tue", "Wed", "Thu"]}
        ariaLabel="Spend trend"
      />,
    );

    expect(screen.getByRole("img", { name: "Spend trend" })).toBeTruthy();
    expect(container.querySelectorAll("path")).toHaveLength(2);
    expect(screen.getByText("Mon")).toBeTruthy();
    expect(screen.getByText("Thu")).toBeTruthy();
  });

  it("formats tooltip values with a currency prefix", () => {
    const { container } = render(
      <Sparkline
        points={[1, 4]}
        labels={["Mon", "Tue"]}
        prefix="$"
        decimals={2}
      />,
    );

    const chart = container.querySelector(".zc-sparkline") as HTMLElement;
    chart.getBoundingClientRect = () => ({ left: 0, width: 100 }) as DOMRect;
    fireEvent.pointerMove(chart, { clientX: 50 });

    expect(screen.getByText("$4.00")).toBeTruthy();
  });

  it("does not crash when no points are provided", () => {
    render(<Sparkline points={[]} />);
    expect(screen.getByRole("img", { name: "Trend chart" })).toBeTruthy();
  });
});
