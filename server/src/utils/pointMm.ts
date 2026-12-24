import { z } from "zod";

export const planPoint = z.object({ x: z.number(), y: z.number() });

export const modelPoint = z.object({ x: z.number(), y: z.number(), z: z.number().optional() });
