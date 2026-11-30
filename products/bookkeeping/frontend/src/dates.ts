// Dates come from the API as ISO "YYYY-MM-DD" and are shown the Dutch way: 31-03-2028.

export function formatDate(iso: string | null | undefined): string {
  const match = /^(\d{4})-(\d{2})-(\d{2})/.exec(iso ?? '')
  return match ? `${match[3]}-${match[2]}-${match[1]}` : ''
}
