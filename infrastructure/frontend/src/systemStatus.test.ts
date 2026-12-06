import { describe, expect, it } from 'vitest'
import type { SystemStatus } from './api'
import { formatBytes, statusRows } from './systemStatus'

const base: SystemStatus = {
  status: 'Healthy', database: 'Available', worker: 'Running', workerSeenAt: '2026-12-07T10:00:00Z', workerVersion: '1.0.0',
  pendingOutbox: 0, failedOutbox: 0, lastSyncFinishedAt: null, lastSyncDisposition: null,
  backup: { state: 'Recent', latestAt: '2026-12-07T03:00:00Z', latestBytes: 2048, count: 3 },
  disk: { freeBytes: 500 * 1024 ** 3, totalBytes: 1000 * 1024 ** 3, freePercent: 50, state: 'Ok' },
  providerMode: 'Synthetic', version: '1.0.0', checkedAt: '2026-12-07T10:00:05Z',
}

describe('system status rows', () => {
  it('shows a healthy server in green', () => {
    expect(statusRows(base).map((r) => r.tone)).toEqual(['ok', 'ok', 'ok', 'ok', 'ok'])
  })

  it('flags a silent worker, a missed backup, low disk and failed messages', () => {
    const rows = statusRows({ ...base, worker: 'Stale', backup: { ...base.backup, state: 'Old' }, disk: { ...base.disk!, freePercent: 5, state: 'Low' }, failedOutbox: 2 })
    expect(rows.map((r) => [r.label, r.tone])).toEqual([['Database', 'ok'], ['Worker', 'bad'], ['Backups', 'bad'], ['Disk', 'bad'], ['Background queue', 'bad']])
    expect(rows[1]?.value).toBe('Not responding')
  })

  it('handles missing backup folder and unknown disk without alarms', () => {
    const rows = statusRows({ ...base, backup: { state: 'NotConfigured', latestAt: null, latestBytes: null, count: 0 }, disk: null })
    expect(rows[2]?.tone).toBe('info')
    expect(rows[3]?.value).toBe('Unknown')
  })

  it('formats sizes', () => {
    expect(formatBytes(512)).toBe('512 B')
    expect(formatBytes(1536)).toBe('1.5 KB')
    expect(formatBytes(null)).toBe('—')
  })
})
