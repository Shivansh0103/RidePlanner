import { render, screen } from "@testing-library/react";
import { describe, expect, it, vi } from "vitest";

import PlacePhotoBanner from "../components/PlacePhotoBanner";

const mockUsePlacePhoto = vi.fn();

vi.mock("../hooks/usePlacePhoto", () => ({
  usePlacePhoto: (...args: unknown[]) => mockUsePlacePhoto(...args),
}));

vi.mock("../hooks/useInViewport", () => ({
  useInViewport: () => ({ ref: { current: null }, hasEntered: true }),
}));

describe("PlacePhotoBanner", () => {
  it("renders nothing visible when photo is unavailable", () => {
    mockUsePlacePhoto.mockReturnValue({
      imageUrl: null,
      attributionText: null,
      attributionUri: null,
      isLoading: false,
    });

    const { queryByRole } = render(<PlacePhotoBanner placeId="ChIJ1" alt="Leh" />);
    expect(queryByRole("img")).not.toBeInTheDocument();
  });

  it("renders image and required Google attribution when loaded", () => {
    mockUsePlacePhoto.mockReturnValue({
      imageUrl: "blob:http://localhost/photo-1",
      attributionText: "Aarav Verma",
      attributionUri: "https://maps.google.com/contrib/1",
      isLoading: false,
    });

    render(<PlacePhotoBanner placeId="ChIJ1" alt="Leh Palace" showAttribution />);
    expect(screen.getByRole("img", { name: "Leh Palace" })).toHaveAttribute(
      "src",
      "blob:http://localhost/photo-1"
    );
    const link = screen.getByRole("link", { name: "Aarav Verma" });
    expect(link).toHaveAttribute("href", "https://maps.google.com/contrib/1");
  });
});
