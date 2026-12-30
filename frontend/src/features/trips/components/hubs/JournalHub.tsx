import AssessmentIcon from "@mui/icons-material/Assessment";
import CollectionsIcon from "@mui/icons-material/Collections";
import { Box, Chip, Stack } from "@mui/material";

import { MemoriesSection } from "@/features/memories";
import { TripSummarySection } from "@/features/summary";

import type { JournalSectionKey } from "../../utils/tripTabs";

interface JournalHubProps {
  tripId: string;
  activeSection: JournalSectionKey;
  onSectionChange: (section: JournalSectionKey) => void;
}

const JOURNAL_ITEMS: Array<{
  key: JournalSectionKey;
  label: string;
  icon: React.ReactElement;
}> = [
  { key: "summary", label: "Summary", icon: <AssessmentIcon sx={{ fontSize: 15 }} /> },
  { key: "memories", label: "Memories", icon: <CollectionsIcon sx={{ fontSize: 15 }} /> },
];

export default function JournalHub({
  tripId,
  activeSection,
  onSectionChange,
}: JournalHubProps) {
  return (
    <Stack spacing={2.5} role="tabpanel">
      <Stack direction="row" spacing={0.8} sx={{ alignItems: "center" }}>
        {JOURNAL_ITEMS.map((item) => {
          const selected = activeSection === item.key;
          return (
            <Chip
              key={item.key}
              icon={item.icon}
              label={item.label}
              onClick={() => onSectionChange(item.key)}
              variant={selected ? "filled" : "outlined"}
              color={selected ? "primary" : "default"}
              sx={{
                fontWeight: selected ? 700 : 600,
                fontSize: "0.75rem",
                height: 32,
                px: 0.5,
              }}
            />
          );
        })}
      </Stack>

      <Box>
        {activeSection === "summary" && <TripSummarySection tripId={tripId} />}
        {activeSection === "memories" && <MemoriesSection tripId={tripId} />}
      </Box>
    </Stack>
  );
}
