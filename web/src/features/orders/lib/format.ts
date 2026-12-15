// Fixed, so that every user sees the same instant in the same way, whatever the browser time zone.
const timeZone = 'America/Sao_Paulo';

const currency = new Intl.NumberFormat('pt-BR', {
  style: 'currency',
  currency: 'BRL',
});
const dateTime = new Intl.DateTimeFormat('pt-BR', {
  dateStyle: 'short',
  timeStyle: 'short',
  timeZone,
});
const dateTimeWithSeconds = new Intl.DateTimeFormat('pt-BR', {
  dateStyle: 'short',
  timeStyle: 'medium',
  timeZone,
});
const time = new Intl.DateTimeFormat('pt-BR', {
  timeStyle: 'medium',
  timeZone,
});

export function formatCurrency(amount: number): string {
  return currency.format(amount);
}

export function formatDateTime(instant: string): string {
  return dateTime.format(new Date(instant));
}

export function formatDateTimeWithSeconds(instant: string): string {
  return dateTimeWithSeconds.format(new Date(instant));
}

export function formatTime(timestamp: number): string {
  return time.format(timestamp);
}

/** The end of the id: a UUID v7 starts with its creation time, which nearby orders share. */
export function shortId(id: string): string {
  return id.slice(-8);
}
