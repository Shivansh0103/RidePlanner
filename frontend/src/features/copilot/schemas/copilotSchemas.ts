import { z } from "zod";

export const COPILOT_SCHEMA_VERSION = "1.0";
export const COPILOT_MIN_PROMPT_LENGTH = 10;
export const COPILOT_MAX_PROMPT_LENGTH = 1500;
export const COPILOT_MIN_INSTRUCTION_LENGTH = 3;
export const COPILOT_MAX_INSTRUCTION_LENGTH = 600;
export const COPILOT_MIN_CHAT_LENGTH = 2;
export const COPILOT_MAX_CHAT_LENGTH = 800;
export const COPILOT_MAX_CHAT_HISTORY = 16;

export const generatePromptSchema = z.object({
  prompt: z
    .string()
    .trim()
    .min(
      COPILOT_MIN_PROMPT_LENGTH,
      `Describe your ride in at least ${COPILOT_MIN_PROMPT_LENGTH} characters.`
    )
    .max(
      COPILOT_MAX_PROMPT_LENGTH,
      `Prompt cannot exceed ${COPILOT_MAX_PROMPT_LENGTH} characters.`
    ),
  preferredStartDate: z.string().optional().nullable(),
  targetBudget: z
    .number()
    .min(0, "Target budget cannot be negative.")
    .optional()
    .nullable(),
  vehicleMileageKmPerLitre: z
    .number()
    .positive("Mileage must be positive.")
    .max(200, "Mileage cannot exceed 200 km/L.")
    .optional()
    .nullable(),
  fuelPricePerLitre: z
    .number()
    .positive("Fuel price must be greater than zero.")
    .optional()
    .nullable(),
});

export const refineInstructionSchema = z.object({
  instruction: z
    .string()
    .trim()
    .min(
      COPILOT_MIN_INSTRUCTION_LENGTH,
      `Refinement instruction must be at least ${COPILOT_MIN_INSTRUCTION_LENGTH} characters.`
    )
    .max(
      COPILOT_MAX_INSTRUCTION_LENGTH,
      `Refinement instruction cannot exceed ${COPILOT_MAX_INSTRUCTION_LENGTH} characters.`
    ),
});

export const discussMessageSchema = z.object({
  message: z
    .string()
    .trim()
    .min(
      COPILOT_MIN_CHAT_LENGTH,
      `Enter at least ${COPILOT_MIN_CHAT_LENGTH} characters to ask Copilot.`
    )
    .max(
      COPILOT_MAX_CHAT_LENGTH,
      `Question cannot exceed ${COPILOT_MAX_CHAT_LENGTH} characters.`
    ),
});

export const draftMetadataSchema = z
  .object({
    name: z
      .string()
      .trim()
      .min(3, "Trip name must be at least 3 characters.")
      .max(100, "Trip name cannot exceed 100 characters."),
    description: z
      .string()
      .max(500, "Description cannot exceed 500 characters.")
      .nullable(),
    startDate: z.string().min(1, "Start date is required."),
    endDate: z.string().min(1, "End date is required."),
  })
  .refine((data) => data.endDate >= data.startDate, {
    path: ["endDate"],
    message: "End date must be on or after start date.",
  });

export type GeneratePromptFormValues = z.infer<typeof generatePromptSchema>;
export type RefineInstructionFormValues = z.infer<typeof refineInstructionSchema>;
