export const copilotKeys = {
  all: ["copilot"] as const,
  status: () => [...copilotKeys.all, "status"] as const,
};
