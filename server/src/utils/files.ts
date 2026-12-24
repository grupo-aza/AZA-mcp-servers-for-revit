import { z } from "zod";

/** Exporting, saving or linking a large model can keep Revit busy far longer than other commands. */
export const FILE_TIMEOUT = { timeoutMinutes: 30 };

export const EXPORT_HELP =
  "Existing files are never replaced unless overwrite is true. Large exports take minutes and Revit doesn't respond meanwhile. Tell the user where the files are.";

export const exportOptions = {
  folder: z
    .string()
    .optional()
    .describe("Full path of the folder to save to; created if needed. Default: a folder 'Exportados' beside the model's file"),
  overwrite: z.boolean().optional().describe("Replace files of the same name. Only if the user agreed"),
};
