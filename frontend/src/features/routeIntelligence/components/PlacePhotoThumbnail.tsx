import { Box, Link, Skeleton, Typography } from "@mui/material";

import type { PhotoWidth } from "../api/routeIntelligenceApi";
import { useInViewport } from "../hooks/useInViewport";
import { usePlacePhoto } from "../hooks/usePlacePhoto";

interface PlacePhotoThumbnailProps {
  placeId: string | null | undefined;
  alt: string;
  size?: number | string;
  height?: number | string;
  borderRadius?: number;
  maxWidth?: PhotoWidth;
  showAttribution?: boolean;
  lazy?: boolean;
  fallback?: React.ReactNode;
  onClick?: () => void;
}

export default function PlacePhotoThumbnail({
  placeId,
  alt,
  size = 56,
  height,
  borderRadius = 2,
  maxWidth = 400,
  showAttribution = false,
  lazy = true,
  fallback = null,
  onClick,
}: PlacePhotoThumbnailProps) {
  const { ref, hasEntered } = useInViewport();
  const shouldFetch = lazy ? hasEntered : true;
  const { imageUrl, attributionText, attributionUri, isLoading } = usePlacePhoto(
    placeId,
    maxWidth,
    shouldFetch
  );

  if (!placeId) {
    return fallback ? <>{fallback}</> : null;
  }

  // Keep layout box mounted until the photo actually resolves so IntersectionObserver can fire.
  const waitingForViewportOrFetch = !shouldFetch || isLoading;
  const hasVisibleContent = Boolean(imageUrl) || Boolean(fallback) || waitingForViewportOrFetch;

  if (!hasVisibleContent) {
    return null;
  }

  return (
    <Box
      ref={ref}
      onClick={
        onClick && imageUrl
          ? (e) => {
              e.stopPropagation();
              onClick();
            }
          : undefined
      }
      sx={{
        position: "relative",
        width: size,
        height: height ?? size,
        flexShrink: 0,
        borderRadius,
        overflow: "hidden",
        bgcolor: imageUrl ? "#0f172a" : "transparent",
        display: "block",
        cursor: onClick && imageUrl ? "zoom-in" : "inherit",
        transition: "transform 0.18s ease",
        "&:hover": onClick && imageUrl ? { transform: "scale(1.04)" } : undefined,
      }}
    >
      {imageUrl ? (
        <>
          <Box
            component="img"
            src={imageUrl}
            alt={alt}
            loading="lazy"
            sx={{
              width: "100%",
              height: "100%",
              objectFit: "cover",
              display: "block",
            }}
          />
          {showAttribution && attributionText && (
            <Box
              onClick={(e) => e.stopPropagation()}
              sx={{
                position: "absolute",
                bottom: 3,
                right: 6,
                maxWidth: "85%",
                overflow: "hidden",
                whiteSpace: "nowrap",
                textOverflow: "ellipsis",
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
                    fontSize: "0.5rem",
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
                    fontSize: "0.5rem",
                    lineHeight: 1,
                    color: "#ffffff",
                    textShadow: "0 1px 2px rgba(0,0,0,0.65)",
                  }}
                  noWrap
                >
                  {attributionText}
                </Typography>
              )}
            </Box>
          )}
        </>
      ) : waitingForViewportOrFetch ? (
        <Skeleton
          variant="rounded"
          width="100%"
          height="100%"
          animation="wave"
          sx={{ borderRadius }}
        />
      ) : (
        fallback
      )}
    </Box>
  );
}
