import { z } from 'zod'

export const tokenPairSchema = z.object({
  accessToken: z.string().min(1).max(16384),
  expiresAt: z.iso.datetime({ offset: true }),
  refreshToken: z.string().min(1).max(1024),
  refreshExpiresAt: z.iso.datetime({ offset: true }),
})
export type TokenPair = z.infer<typeof tokenPairSchema>

// Metadata validation is an early UX check. The server verifies bytes and access.
export const evidenceFileSchema = z.object({
  size: z.number().int().min(1).max(5 * 1024 * 1024),
  type: z.enum(['image/png', 'image/jpeg', 'application/pdf']),
})
