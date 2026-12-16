import { enter } from '@/lib/auth/session';

import type { LoginValues, RegisterValues } from '../schemas/credentials';

export function login(values: LoginValues) {
  return enter('/auth/login', values);
}

export function register(values: RegisterValues) {
  return enter('/auth/register', values);
}
