import AltRouteIcon from "@mui/icons-material/AltRoute";
import CallIcon from "@mui/icons-material/Call";
import ReceiptLongIcon from "@mui/icons-material/ReceiptLong";
import { Button, Paper, Stack } from "@mui/material";

import type { EmergencyContact } from "@/features/contacts";

interface MobileTripQuickBarProps {
  primaryContact?: EmergencyContact;
  onOpenRoute: () => void;
  onOpenBudget: () => void;
  onOpenContacts: () => void;
}

/**
 * Thumb-zone quick actions shown only on mobile viewports (<md) for Active ("On the Road") trips.
 */
export default function MobileTripQuickBar({
  primaryContact,
  onOpenRoute,
  onOpenBudget,
  onOpenContacts,
}: MobileTripQuickBarProps) {
  return (
    <Paper
      elevation={8}
      sx={{
        display: { xs: "block", md: "none" },
        position: "fixed",
        bottom: 0,
        left: 0,
        right: 0,
        zIndex: 1100,
        px: 1.5,
        py: 1,
        borderTop: "1px solid",
        borderColor: "divider",
        borderRadius: 0,
        bgcolor: "background.paper",
      }}
    >
      <Stack direction="row" spacing={1}>
        <Button
          fullWidth
          size="small"
          variant="outlined"
          startIcon={<AltRouteIcon sx={{ fontSize: 16 }} />}
          onClick={onOpenRoute}
          sx={{ textTransform: "none", fontWeight: 700, py: 0.75 }}
        >
          Route
        </Button>
        <Button
          fullWidth
          size="small"
          variant="outlined"
          startIcon={<ReceiptLongIcon sx={{ fontSize: 16 }} />}
          onClick={onOpenBudget}
          sx={{ textTransform: "none", fontWeight: 700, py: 0.75 }}
        >
          Expense
        </Button>
        {primaryContact ? (
          <Button
            fullWidth
            size="small"
            variant="contained"
            color="error"
            component="a"
            href={`tel:${primaryContact.phone}`}
            startIcon={<CallIcon sx={{ fontSize: 16 }} />}
            sx={{ textTransform: "none", fontWeight: 700, py: 0.75 }}
          >
            ICE
          </Button>
        ) : (
          <Button
            fullWidth
            size="small"
            variant="contained"
            color="error"
            startIcon={<CallIcon sx={{ fontSize: 16 }} />}
            onClick={onOpenContacts}
            sx={{ textTransform: "none", fontWeight: 700, py: 0.75 }}
          >
            ICE
          </Button>
        )}
      </Stack>
    </Paper>
  );
}
