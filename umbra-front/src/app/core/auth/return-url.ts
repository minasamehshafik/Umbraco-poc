/** Keeps post-login navigation inside this app. */
export function safeReturnUrl(value: string | null | undefined): string {
  if (!value || !value.startsWith('/') || value.startsWith('//') || value.startsWith('/\\')) {
    return '/';
  }

  if (value.startsWith('/login') || value.startsWith('/register')) {
    return '/';
  }

  return value;
}
