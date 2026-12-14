/** Top banner text. It names the observer mode the server reports, so it never claims "synthetic" while SDM reads real GitHub. */
export interface Banner { title: string; text: string }

const executions = 'Executions run only a scripted agent in an isolated workspace; integration produces a patch you apply yourself.'

export function providerBanner(providerMode: string | null): Banner {
  if (providerMode === 'GitHub') {
    return { title: 'Read-only GitHub', text: `SDM reads allowlisted repositories only. No repository writes, no AI services. ${executions}` }
  }

  return { title: 'Synthetic data', text: `No live GitHub connection, no repository writes, no AI services. ${executions}` }
}
