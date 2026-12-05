import { render, screen } from "@testing-library/react";
import { describe, expect, it } from "vitest";
import { UsageRing } from "./UsageRing";

describe("UsageRing", () => {
  it("exposes the rounded value to assistive technology", () => {
    render(<UsageRing value={78.4} label="GPU utilization" caption="GPU" />);
    expect(
      screen.getByRole("img", { name: "GPU utilization: 78% (GPU)" }),
    ).toBeTruthy();
    expect(screen.getByText("78%")).toBeTruthy();
  });

  it("clamps values into the 0-100 range", () => {
    render(<UsageRing value={140} label="CPU" />);
    expect(screen.getByRole("img", { name: "CPU: 100%" })).toBeTruthy();
  });
});
