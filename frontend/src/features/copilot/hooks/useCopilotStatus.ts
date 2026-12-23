import { useQuery } from "@tanstack/react-query";

import * as copilotApi from "../api/copilotApi";
import { copilotKeys } from "../api/copilotKeys";

export function useCopilotStatus() {
  return useQuery({
    queryKey: copilotKeys.status(),
    queryFn: copilotApi.getCopilotStatus,
    staleTime: 60_000,
    retry: false,
  });
}
