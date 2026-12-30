import AddIcon from "@mui/icons-material/Add";
import AutoAwesomeIcon from "@mui/icons-material/AutoAwesome";
import DashboardIcon from "@mui/icons-material/Dashboard";
import ExploreIcon from "@mui/icons-material/Explore";
import MenuIcon from "@mui/icons-material/Menu";
import SettingsIcon from "@mui/icons-material/Settings";
import TwoWheelerIcon from "@mui/icons-material/TwoWheeler";
import {
  Box,
  Button,
  Chip,
  Divider,
  Drawer,
  IconButton,
  List,
  ListItem,
  ListItemButton,
  ListItemIcon,
  ListItemText,
  Stack,
  Typography,
  useMediaQuery,
  useTheme,
} from "@mui/material";
import { useEffect, useState } from "react";
import { Outlet, useLocation, useNavigate } from "react-router-dom";

import { UserMenu } from "@/features/auth";
import { GlobalCopilotDrawer } from "@/features/copilot";
import { useTrips } from "@/features/trips";
import { ThemeToggle } from "@/shared/components";

const SIDEBAR_WIDTH = 224;

export default function MainLayout() {
  const theme = useTheme();
  const isDark = theme.palette.mode === "dark";
  const isMobile = useMediaQuery(theme.breakpoints.down("md"));
  const location = useLocation();
  const navigate = useNavigate();
  const [mobileOpen, setMobileOpen] = useState(false);

  const { data: trips = [] } = useTrips();
  const activeTrip = trips.find((t) => t.status === "Active");

  // Detect if we are inside a trip page (/trips/:id or /trips/:id/edit where id != 'new')
  const tripPathMatch = location.pathname.match(/^\/trips\/([^/]+)(?:\/edit)?$/);
  const currentTripId =
    tripPathMatch && tripPathMatch[1] !== "new" ? tripPathMatch[1] : null;
  const currentTrip = currentTripId ? trips.find((t) => t.id === currentTripId) : null;

  useEffect(() => {
    if (currentTripId) {
      localStorage.setItem("last_active_trip_id", currentTripId);
    }
  }, [currentTripId]);

  // Consistent, calm global navigation — in-trip sections live solely in TripDetailsPage's 6 hub tabs.
  const globalNavItems = [
    { label: "Home", path: "/dashboard", icon: <DashboardIcon fontSize="small" /> },
    {
      label: "Trips",
      path: "/trips",
      icon: <ExploreIcon fontSize="small" />,
      badge: activeTrip ? "Live" : undefined,
    },
    { label: "AI Copilot", path: "/copilot", icon: <AutoAwesomeIcon fontSize="small" /> },
    { label: "Settings", path: "/settings", icon: <SettingsIcon fontSize="small" /> },
  ];

  const handleDrawerToggle = () => {
    setMobileOpen((prev) => !prev);
  };

  const sidebarContent = (
    <Box
      sx={{
        display: "flex",
        flexDirection: "column",
        height: "100%",
        p: 2,
        bgcolor: isDark ? "#18181b" : "#FFFFFF",
        color: isDark ? "#e5e2e1" : "#090d16",
        borderRight: "1px solid",
        borderColor: "divider",
      }}
    >
      {/* Brand Header */}
      <Box sx={{ mb: 2.5, px: 0.5 }}>
        <Stack
          direction="row"
          spacing={1.2}
          onClick={() => {
            if (isMobile) setMobileOpen(false);
            navigate("/dashboard");
          }}
          sx={{ alignItems: "center", cursor: "pointer" }}
        >
          <Box
            sx={{
              width: 32,
              height: 32,
              borderRadius: 1.5,
              bgcolor: isDark ? "rgba(99, 102, 241, 0.15)" : "rgba(37, 99, 235, 0.1)",
              border: isDark ? "1px solid rgba(99, 102, 241, 0.3)" : "1px solid rgba(37, 99, 235, 0.3)",
              display: "flex",
              alignItems: "center",
              justifyContent: "center",
              color: isDark ? "#818cf8" : "#2563eb",
            }}
          >
            <TwoWheelerIcon sx={{ fontSize: 18 }} />
          </Box>
          <Box>
            <Typography
              variant="subtitle1"
              sx={{
                fontFamily: '"Outfit", sans-serif',
                fontWeight: 800,
                fontStyle: "italic",
                color: isDark ? "#bef264" : "#2563eb",
                letterSpacing: "-0.02em",
                lineHeight: 1.1,
              }}
            >
              RidePlanner
            </Typography>
            <Typography
              variant="caption"
              sx={{
                color: "text.secondary",
                fontSize: "0.66rem",
                fontWeight: 500,
              }}
            >
              Road Trip Planner
            </Typography>
          </Box>
        </Stack>
      </Box>

      {/* Primary Action */}
      <Box sx={{ mb: 2 }}>
        <Button
          fullWidth
          variant="contained"
          onClick={() => {
            if (isMobile) setMobileOpen(false);
            navigate("/trips/new");
          }}
          startIcon={<AddIcon sx={{ fontSize: 17 }} />}
          sx={{
            py: 0.9,
            borderRadius: 1.75,
            bgcolor: "primary.main",
            color: "#ffffff",
            fontWeight: 700,
            fontSize: "0.8rem",
            textTransform: "none",
            "&:hover": {
              bgcolor: "primary.dark",
            },
          }}
        >
          New Trip
        </Button>
      </Box>

      {/* Global Navigation */}
      <List sx={{ flexGrow: 1, p: 0, overflowY: "auto" }}>
        {globalNavItems.map((item) => {
          const active =
            item.path === "/dashboard"
              ? location.pathname === "/dashboard" || location.pathname === "/"
              : item.path === "/trips"
                ? location.pathname.startsWith("/trips") && location.pathname !== "/trips/new"
                : location.pathname.startsWith(item.path);

          return (
            <ListItem key={item.path} disablePadding sx={{ mb: 0.6 }}>
              <ListItemButton
                onClick={() => {
                  if (isMobile) setMobileOpen(false);
                  navigate(item.path);
                }}
                selected={active}
                sx={{
                  borderRadius: 1.5,
                  py: 0.95,
                  px: 1.4,
                  bgcolor: active ? (isDark ? "#201f1f" : "#EEF2FF") : "transparent",
                  color: active ? (isDark ? "#a5b4fc" : "#2563eb") : "text.secondary",
                  borderRight: active
                    ? `3px solid ${isDark ? "#6366f1" : "#2563eb"}`
                    : "3px solid transparent",
                  transition: "all 0.15s ease",
                  "&:hover": {
                    bgcolor: active
                      ? isDark ? "#201f1f" : "#EEF2FF"
                      : isDark ? "rgba(255, 255, 255, 0.04)" : "rgba(37, 99, 235, 0.04)",
                    color: "text.primary",
                  },
                  "&.Mui-selected": {
                    bgcolor: isDark ? "#201f1f" : "#EEF2FF",
                    color: isDark ? "#a5b4fc" : "#2563eb",
                  },
                }}
              >
                <ListItemIcon
                  sx={{
                    minWidth: 32,
                    color: active ? (isDark ? "#818cf8" : "#2563eb") : "text.secondary",
                  }}
                >
                  {item.icon}
                </ListItemIcon>
                <ListItemText
                  primary={
                    <Typography
                      sx={{
                        fontSize: "0.85rem",
                        fontWeight: active ? 700 : 500,
                      }}
                    >
                      {item.label}
                    </Typography>
                  }
                />
                {item.badge && (
                  <Chip
                    label={item.badge}
                    size="small"
                    sx={{
                      height: 18,
                      fontSize: "0.6rem",
                      fontWeight: 700,
                      bgcolor: isDark ? "rgba(190, 242, 100, 0.16)" : "rgba(5, 150, 105, 0.12)",
                      color: isDark ? "#bef264" : "#059669",
                    }}
                  />
                )}
              </ListItemButton>
            </ListItem>
          );
        })}
      </List>

      {/* Active Trip Quick Jump */}
      {activeTrip && currentTripId !== activeTrip.id && (
        <Box
          onClick={() => {
            if (isMobile) setMobileOpen(false);
            navigate(`/trips/${activeTrip.id}`);
          }}
          sx={{
            mb: 1.5,
            p: 1.25,
            borderRadius: 1.75,
            bgcolor: isDark ? "rgba(190, 242, 100, 0.06)" : "rgba(5, 150, 105, 0.06)",
            border: "1px solid",
            borderColor: isDark ? "rgba(190, 242, 100, 0.25)" : "rgba(5, 150, 105, 0.25)",
            cursor: "pointer",
            transition: "border-color 0.2s ease",
            "&:hover": {
              borderColor: isDark ? "#bef264" : "#059669",
            },
          }}
        >
          <Stack direction="row" spacing={0.8} sx={{ alignItems: "center", mb: 0.25 }}>
            <Box
              className="pulse-telemetry"
              sx={{
                width: 6,
                height: 6,
                borderRadius: "50%",
                bgcolor: isDark ? "#bef264" : "#059669",
              }}
            />
            <Typography
              sx={{
                color: isDark ? "#bef264" : "#059669",
                fontWeight: 700,
                fontSize: "0.64rem",
                letterSpacing: "0.04em",
                textTransform: "uppercase",
              }}
            >
              On the Road
            </Typography>
          </Stack>
          <Typography
            variant="body2"
            sx={{
              color: "text.primary",
              fontWeight: 700,
              fontSize: "0.8rem",
              whiteSpace: "nowrap",
              overflow: "hidden",
              textOverflow: "ellipsis",
            }}
          >
            {activeTrip.name}
          </Typography>
        </Box>
      )}

      <Box sx={{ mb: 1.5, display: "flex", justifyContent: "center" }}>
        <ThemeToggle size="small" />
      </Box>

      <Divider sx={{ mb: 1.5, borderColor: "divider" }} />

      <UserMenu />
    </Box>
  );

  return (
    <Box sx={{ display: "flex", minHeight: "100vh", bgcolor: "background.default", overflowX: "hidden" }}>
      {/* Desktop Persistent Sidebar */}
      <Box
        component="nav"
        sx={{
          width: { md: SIDEBAR_WIDTH },
          flexShrink: { md: 0 },
          display: { xs: "none", md: "block" },
        }}
      >
        <Drawer
          variant="permanent"
          sx={{
            "& .MuiDrawer-paper": {
              boxSizing: "border-box",
              width: SIDEBAR_WIDTH,
              border: "none",
              bgcolor: isDark ? "#18181b" : "#FFFFFF",
            },
          }}
          open
        >
          {sidebarContent}
        </Drawer>
      </Box>

      {/* Mobile Temporary Drawer */}
      <Drawer
        variant="temporary"
        open={mobileOpen}
        onClose={handleDrawerToggle}
        ModalProps={{ keepMounted: true }}
        sx={{
          display: { xs: "block", md: "none" },
          "& .MuiDrawer-paper": {
            boxSizing: "border-box",
            width: SIDEBAR_WIDTH,
            border: "none",
            bgcolor: isDark ? "#18181b" : "#FFFFFF",
          },
        }}
      >
        {sidebarContent}
      </Drawer>

      {/* Main Content Area */}
      <Box
        component="main"
        sx={{
          flexGrow: 1,
          width: { xs: "100%", md: `calc(100% - ${SIDEBAR_WIDTH}px)` },
          minHeight: "100vh",
          display: "flex",
          flexDirection: "column",
          bgcolor: "background.default",
          overflowX: "hidden",
        }}
      >
        {/* Mobile Header Bar */}
        {isMobile && (
          <Box
            sx={{
              display: "flex",
              alignItems: "center",
              justifyContent: "space-between",
              p: 1.5,
              borderBottom: "1px solid",
              borderColor: "divider",
              bgcolor: isDark ? "#18181b" : "#FFFFFF",
            }}
          >
            <IconButton onClick={handleDrawerToggle} aria-label="Open navigation menu" sx={{ color: "text.primary" }}>
              <MenuIcon />
            </IconButton>

            <Stack direction="row" spacing={1} sx={{ alignItems: "center" }}>
              <TwoWheelerIcon sx={{ color: isDark ? "#818cf8" : "#2563eb", fontSize: 20 }} />
              <Typography
                variant="subtitle1"
                sx={{
                  fontFamily: '"Outfit", sans-serif',
                  fontWeight: 800,
                  fontStyle: "italic",
                  color: isDark ? "#bef264" : "#2563eb",
                }}
              >
                RidePlanner
              </Typography>
            </Stack>

            <Stack direction="row" spacing={0.5} sx={{ alignItems: "center" }}>
              <ThemeToggle size="small" />
              <IconButton onClick={() => navigate("/trips/new")} aria-label="Create new trip" sx={{ color: isDark ? "#818cf8" : "#2563eb" }}>
                <AddIcon />
              </IconButton>
            </Stack>
          </Box>
        )}

        {/* Dynamic Page Content Viewport */}
        <Box
          sx={{
            flexGrow: 1,
            p: { xs: 2, sm: 3, md: 3.5 },
            maxWidth: "100%",
            boxSizing: "border-box",
            overflowX: "hidden",
          }}
        >
          <Outlet />
        </Box>
      </Box>

      <GlobalCopilotDrawer
        currentTripId={currentTripId}
        currentTrip={currentTrip ?? null}
      />
    </Box>
  );
}
