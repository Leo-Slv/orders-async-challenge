import { vi } from 'vitest';

/** What the application asked of the navigation. */
export const router = { replace: vi.fn<(address: string) => void>() };

/** Takes the place of next/navigation in vi.mock. */
export const useRouter = () => router;
