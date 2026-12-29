import { Box, Link, Typography } from "@mui/material";

import type { PhotoWidth } from "../api/routeIntelligenceApi";
import { useInViewport } from "../hooks/useInViewport";
import { usePlacePhoto } from "../hooks/usePlacePhoto";

interface PlacePhotoBannerProps {
  placeId: string | null | undefined;
  alt: string;
  maxWidth?: PhotoWidth;
  scrim?: string;
  showAttribution?: boolean;
  lazy?: boolean;
  onClick?: () => void;
}

export default function PlacePhotoBanner({
  placeId,
  alt,
  maxWidth = 640,
  scrim = "linear-gradient(180deg, rgba(15, 23, 42, 0.15) 0%, rgba(15, 23, 42, 0.65) 100%)",
  showAttribution = true,
  lazy = true,
  onClick,
}: PlacePhotoBannerProps) {
  const { ref, hasEntered } = useInViewport();

  const shouldFetch = lazy ? hasEntered : true;
  const { imageUrl, attributionText, attributionUri } = usePlacePhoto(
    placeId,
    maxWidth,
    shouldFetch
  );

  return (
    <Box
      ref={ref}
      sx={{
        position: "absolute",
        inset: 0,
        pointerEvents: onClick && imageUrl ? "auto" : "none",
        overflow: "hidden",
      }}
    >
      {imageUrl && (
        <>
          <Box
            component="img"
            src={imageUrl}
            alt={alt}
            loading="lazy"
            onClick={
              onClick
                ? (e) => {
                    e.stopPropagation();
                    onClick();
                  }
                : undefined
            }
            sx={{
              width: "100%",
              height: "100%",
              objectFit: "cover",
              objectPosition: "center",
              display: "block",
              cursor: onClick ? "pointer" : "inherit",
              transition: "transform 0.5s ease",
            }}
          />
          <Box
            sx={{
              position: "absolute",
              inset: 0,
              background: scrim,
              pointerEvents: "none",
            }}
          />
          {showAttribution && attributionText && (
            <Box
              onClick={(e) => e.stopPropagation()}
              sx={{
                position: "absolute",
                bottom: 4,
                right: 7,
                zIndex: 3,
                pointerEvents: "auto",
                opacity: 0.52,
                transition: "opacity 0.2s ease",
                "&:hover": { opacity: 0.95 },
              }}
            >
              {attributionUri ? (
                <Link
                  href={attributionUri}
                  target="_blank"
                  rel="noopener noreferrer"
                  underline="hover"
                  sx={{
                    fontSize: "0.52rem",
                    lineHeight: 1,
                    color: "#ffffff",
                    textShadow: "0 1px 2px rgba(0,0,0,0.65)",
                  }}
                >
                  {attributionText}
                </Link>
              ) : (
                <Typography
                  sx={{
                    fontSize: "0.52rem",
                    lineHeight: 1,
                    color: "#ffffff",
                    textShadow: "0 1px 2px rgba(0,0,0,0.65)",
                  }}
                >
                  {attributionText}
                </Typography>
              )}
            </Box>
          )}
        </>
      )}
    </Box>
  );
}
