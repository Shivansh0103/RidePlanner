import ChecklistRtlIcon from "@mui/icons-material/ChecklistRtl";
import ContactPhoneIcon from "@mui/icons-material/ContactPhone";
import FolderSpecialIcon from "@mui/icons-material/FolderSpecial";
import SpeedIcon from "@mui/icons-material/Speed";
import { Box, Chip, Stack } from "@mui/material";

import { ChecklistSection } from "@/features/checklist";
import { EmergencyContactsSection } from "@/features/contacts";
import { DocumentsSection } from "@/features/documents";
import { ReadinessSection } from "@/features/readiness";

import type { PrepareSectionKey } from "../../utils/tripTabs";

interface PrepareHubProps {
  tripId: string;
  activeSection: PrepareSectionKey;
  onSectionChange: (section: PrepareSectionKey) => void;
  readinessScore?: number;
}

const PREPARE_ITEMS: Array<{
  key: PrepareSectionKey;
  label: string;
  icon: React.ReactElement;
}> = [
  { key: "readiness", label: "Readiness", icon: <SpeedIcon sx={{ fontSize: 15 }} /> },
  { key: "checklist", label: "Checklist", icon: <ChecklistRtlIcon sx={{ fontSize: 15 }} /> },
  { key: "documents", label: "Documents", icon: <FolderSpecialIcon sx={{ fontSize: 15 }} /> },
  { key: "contacts", label: "Safety & ICE", icon: <ContactPhoneIcon sx={{ fontSize: 15 }} /> },
];

export default function PrepareHub({
  tripId,
  activeSection,
  onSectionChange,
  readinessScore,
}: PrepareHubProps) {
  return (
    <Stack spacing={2.5} role="tabpanel">
      <Stack
        direction="row"
        spacing={0.8}
        sx={{ flexWrap: "wrap", rowGap: 0.8, alignItems: "center" }}
      >
        {PREPARE_ITEMS.map((item) => {
          const selected = activeSection === item.key;
          const label =
            item.key === "readiness" && readinessScore !== undefined
              ? `Readiness · ${readinessScore}%`
              : item.label;

          return (
            <Chip
              key={item.key}
              icon={item.icon}
              label={label}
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
        {activeSection === "readiness" && <ReadinessSection tripId={tripId} />}
        {activeSection === "checklist" && <ChecklistSection tripId={tripId} />}
        {activeSection === "documents" && <DocumentsSection tripId={tripId} />}
        {activeSection === "contacts" && <EmergencyContactsSection tripId={tripId} />}
      </Box>
    </Stack>
  );
}
