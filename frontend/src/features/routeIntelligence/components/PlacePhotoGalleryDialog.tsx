import ChevronLeftIcon from "@mui/icons-material/ChevronLeft";
import ChevronRightIcon from "@mui/icons-material/ChevronRight";
import CloseIcon from "@mui/icons-material/Close";
import {
  Box,
  CircularProgress,
  Dialog,
  IconButton,
  Link,
  Stack,
  Typography,
} from "@mui/material";
import { useCallback, useEffect, useState } from "react";

import { usePlacePhoto, usePlacePhotosList } from "../hooks/usePlacePhoto";

interface PlacePhotoGalleryDialogProps {
  open: boolean;
  placeId: string | null | undefined;
  title: string;
  onClose: () => void;
}

export default function PlacePhotoGalleryDialog({
  open,
  placeId,
  title,
  onClose,
}: PlacePhotoGalleryDialogProps) {
  const [activeIndex, setActiveIndex] = useState(0);

  const { data: listData, isLoading: isLoadingList } = usePlacePhotosList(
    placeId,
    open
  );
  const count = listData?.count ?? 0;
  const safeIndex = count > 0 ? Math.min(activeIndex, count - 1) : 0;

  const { imageUrl, attributionText, attributionUri, isLoading: isLoadingPhoto } =
    usePlacePhoto(placeId, 1000, open && count > 0, safeIndex);

  const handleClose = useCallback(() => {
    setActiveIndex(0);
    onClose();
  }, [onClose]);

  const handlePrev = useCallback(() => {
    if (count <= 1) return;
    setActiveIndex((idx) => (idx - 1 + count) % count);
  }, [count]);

  const handleNext = useCallback(() => {
    if (count <= 1) return;
    setActiveIndex((idx) => (idx + 1) % count);
  }, [count]);

  useEffect(() => {
    if (!open) return;

    const onKeyDown = (event: KeyboardEvent) => {
      if (event.key === "ArrowLeft") handlePrev();
      else if (event.key === "ArrowRight") handleNext();
    };

    window.addEventListener("keydown", onKeyDown);
    return () => window.removeEventListener("keydown", onKeyDown);
  }, [open, handlePrev, handleNext]);

  const loading = isLoadingList || (count > 0 && isLoadingPhoto && !imageUrl);

  return (
    <Dialog
      open={open}
      onClose={handleClose}
      maxWidth="sm"
      fullWidth
      slotProps={{
        paper: {
          sx: {
            bgcolor: "#0b0d10",
            color: "#f8fafc",
            borderRadius: 2.5,
            overflow: "hidden",
            border: "1px solid rgba(255,255,255,0.12)",
            maxWidth: 680,
          },
        },
      }}
    >
      {/* Header */}
      <Stack
        direction="row"
        sx={{
          px: 2,
          py: 1.25,
          alignItems: "center",
          justifyContent: "space-between",
          borderBottom: "1px solid rgba(255,255,255,0.08)",
        }}
      >
        <Stack direction="row" spacing={1.25} sx={{ alignItems: "baseline", minWidth: 0 }}>
          <Typography variant="subtitle1" sx={{ fontWeight: 800, fontFamily: '"Outfit", sans-serif' }} noWrap>
            {title}
          </Typography>
          {count > 0 && (
            <Typography className="font-mono" sx={{ fontSize: "0.7rem", color: "rgba(255,255,255,0.55)" }}>
              {safeIndex + 1} / {count}
            </Typography>
          )}
        </Stack>

        <IconButton
          aria-label="Close photo gallery"
          onClick={handleClose}
          size="small"
          sx={{ color: "rgba(255,255,255,0.8)", "&:hover": { bgcolor: "rgba(255,255,255,0.1)" } }}
        >
          <CloseIcon fontSize="small" />
        </IconButton>
      </Stack>

      {/* Main Photo Viewport */}
      <Box
        sx={{
          position: "relative",
          minHeight: { xs: 220, sm: 300 },
          maxHeight: "60vh",
          display: "flex",
          alignItems: "center",
          justifyContent: "center",
          bgcolor: "#050608",
        }}
      >
        {loading ? (
          <CircularProgress size={30} sx={{ color: "#818cf8" }} />
        ) : imageUrl ? (
          <Box
            component="img"
            src={imageUrl}
            alt={`${title} photo ${safeIndex + 1}`}
            sx={{
              width: "100%",
              maxHeight: "60vh",
              objectFit: "contain",
              display: "block",
            }}
          />
        ) : (
          <Typography variant="body2" sx={{ color: "rgba(255,255,255,0.55)" }}>
            No photos available for this location.
          </Typography>
        )}

        {count > 1 && (
          <>
            <IconButton
              aria-label="Previous photo"
              onClick={handlePrev}
              sx={{
                position: "absolute",
                left: 12,
                top: "50%",
                transform: "translateY(-50%)",
                bgcolor: "rgba(15,23,42,0.7)",
                color: "#ffffff",
                "&:hover": { bgcolor: "rgba(99,102,241,0.85)" },
              }}
            >
              <ChevronLeftIcon />
            </IconButton>
            <IconButton
              aria-label="Next photo"
              onClick={handleNext}
              sx={{
                position: "absolute",
                right: 12,
                top: "50%",
                transform: "translateY(-50%)",
                bgcolor: "rgba(15,23,42,0.7)",
                color: "#ffffff",
                "&:hover": { bgcolor: "rgba(99,102,241,0.85)" },
              }}
            >
              <ChevronRightIcon />
            </IconButton>
          </>
        )}
      </Box>

      {/* Footer: Dots + ultra-subtle attribution */}
      <Stack
        direction="row"
        sx={{
          px: 2,
          py: 1,
          alignItems: "center",
          justifyContent: "space-between",
          borderTop: "1px solid rgba(255,255,255,0.08)",
          minHeight: 36,
        }}
      >
        <Stack direction="row" spacing={0.75} sx={{ alignItems: "center" }}>
          {count > 1 &&
            Array.from({ length: count }).map((_, idx) => (
              <Box
                key={idx}
                component="button"
                type="button"
                aria-label={`View photo ${idx + 1}`}
                onClick={() => setActiveIndex(idx)}
                sx={{
                  width: idx === safeIndex ? 18 : 7,
                  height: 7,
                  p: 0,
                  border: "none",
                  borderRadius: 999,
                  cursor: "pointer",
                  bgcolor: idx === safeIndex ? "#818cf8" : "rgba(255,255,255,0.28)",
                  transition: "all 0.2s ease",
                }}
              />
            ))}
        </Stack>

        {attributionText && (
          <Typography
            sx={{
              fontSize: "0.56rem",
              color: "rgba(255,255,255,0.45)",
              "&:hover": { color: "rgba(255,255,255,0.82)" },
            }}
          >
            {attributionUri ? (
              <Link
                href={attributionUri}
                target="_blank"
                rel="noopener noreferrer"
                underline="hover"
                color="inherit"
              >
                {attributionText}
              </Link>
            ) : (
              attributionText
            )}
            {" · Google Maps"}
          </Typography>
        )}
      </Stack>
    </Dialog>
  );
}
