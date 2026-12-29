import { useEffect, useRef, useState } from "react";

/**
 * Defers expensive photo/stop fetches until the card enters (or approaches) the viewport.
 */
export function useInViewport(rootMargin = "160px") {
  const ref = useRef<HTMLDivElement | null>(null);
  const [hasEntered, setHasEntered] = useState(() =>
    typeof IntersectionObserver === "undefined"
  );

  useEffect(() => {
    if (hasEntered || !ref.current || typeof IntersectionObserver === "undefined") {
      return;
    }

    const observer = new IntersectionObserver(
      (entries) => {
        if (entries.some((e) => e.isIntersecting)) {
          setHasEntered(true);
          observer.disconnect();
        }
      },
      { rootMargin }
    );

    observer.observe(ref.current);
    return () => observer.disconnect();
  }, [hasEntered, rootMargin]);

  return { ref, hasEntered };
}
