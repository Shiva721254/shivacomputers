import type { SystemStatus } from './api'

export type Tone = 'ok' | 'warn' | 'bad' | 'info'

export interface StatusRow {
  label: string
  value: string
  tone: Tone
  hint: string
}

/** Bytes as a short readable size, e.g. "1.4 GB". */
export function formatBytes(bytes: number | null | undefined): string {
  if (bytes == null || bytes < 0) return '—'
  const units = ['B', 'KB', 'MB', 'GB', 'TB']
  let value = bytes
  let unit = 0
  while (value >= 1024 && unit < units.length - 1) {
    value /= 1024
    unit++
  }
  return `${value.toFixed(unit === 0 ? 0 : 1)} ${units[unit]}`
}

const workerRow = (s: SystemStatus): StatusRow => ({
  label: 'Worker',
  value: { Running: 'Running', Stale: 'Not responding', NotSeen: 'Never seen' }[s.worker],
  tone: s.worker === 'Running' ? 'ok' : 'bad',
  hint: s.worker === 'Running' ? `Version ${s.workerVersion ?? '?'}` : 'Check the worker container: docker compose ps / logs worker',
})

const backupRow = (s: SystemStatus): StatusRow => {
  const b = s.backup
  const map: Record<SystemStatus['backup']['state'], [string, Tone, string]> = {
    Recent: ['Up to date', 'ok', `${b.count} kept · newest ${formatBytes(b.latestBytes)}`],
    Old: ['Missed', 'bad', 'Newest backup is older than 26 hours: check the backup container'],
    None: ['No backups yet', 'warn', 'The first daily backup has not run yet'],
    NotConfigured: ['Not visible', 'info', 'The backup folder is not mounted into the API'],
  }
  const [value, tone, hint] = map[b.state]
  return { label: 'Backups', value, tone, hint }
}

const diskRow = (s: SystemStatus): StatusRow =>
  s.disk == null
    ? { label: 'Disk', value: 'Unknown', tone: 'info', hint: 'Disk space could not be read' }
    : {
        label: 'Disk',
        value: `${s.disk.freePercent}% free`,
        tone: s.disk.state === 'Low' ? 'bad' : 'ok',
        hint: `${formatBytes(s.disk.freeBytes)} free of ${formatBytes(s.disk.totalBytes)}`,
      }

const queueRow = (s: SystemStatus): StatusRow => ({
  label: 'Background queue',
  value: s.failedOutbox > 0 ? `${s.failedOutbox} failed` : `${s.pendingOutbox} waiting`,
  tone: s.failedOutbox > 0 ? 'bad' : s.pendingOutbox > 50 ? 'warn' : 'ok',
  hint: s.lastSyncFinishedAt ? `Last sync: ${s.lastSyncDisposition ?? '—'}` : 'No synchronization has finished yet',
})

/** One row per signal, in the order the owner should look at them. */
export function statusRows(s: SystemStatus): StatusRow[] {
  return [
    { label: 'Database', value: s.database, tone: s.database === 'Available' ? 'ok' : 'bad', hint: '' },
    workerRow(s),
    backupRow(s),
    diskRow(s),
    queueRow(s),
  ]
}
