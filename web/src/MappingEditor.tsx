import { useEffect, useMemo, useRef, useState } from 'react'
import { api } from './api/client'
import type { MappingFileInfo, Reason, Rule } from './api/types'
import { describeReason } from './reasons'

type Status =
  | { kind: 'idle' }
  | { kind: 'saved' }
  | { kind: 'refused'; reasons: Reason[] }
  | { kind: 'broken'; reasons: Reason[] }
  | { kind: 'error'; message: string }

interface Parsed {
  mounts?: { segment?: unknown; at?: unknown }[]
  rules?: Partial<Rule>[]
}

function parse(text: string): { value: Parsed | null; error: string | null } {
  try {
    const value = JSON.parse(text) as unknown
    if (value === null || typeof value !== 'object' || Array.isArray(value)) {
      return { value: null, error: 'The file must be a JSON object.' }
    }
    return { value: value as Parsed, error: null }
  } catch (e) {
    return { value: null, error: (e as Error).message }
  }
}

function ReasonList({ reasons }: { reasons: Reason[] }) {
  return (
    <ul className="reasons">
      {reasons.map((r, i) => (
        <li key={i}>
          <strong>{r.code}</strong>: {describeReason(r)}
        </li>
      ))}
    </ul>
  )
}

/** Mapping editor (REQ-18 to REQ-20): pick a file, edit its JSON, save through the API's checks. */
export default function MappingEditor() {
  const [files, setFiles] = useState<MappingFileInfo[]>([])
  const [selected, setSelected] = useState<MappingFileInfo | null>(null)
  const [text, setText] = useState('')
  const [loaded, setLoaded] = useState('')
  const [status, setStatus] = useState<Status>({ kind: 'idle' })
  const [busy, setBusy] = useState(false)
  const textRef = useRef(text)
  const selectedRef = useRef<string | null>(null)
  useEffect(() => {
    textRef.current = text
    selectedRef.current = selected?.id ?? null
  }, [text, selected])

  useEffect(() => {
    api
      .mappings()
      .then(setFiles)
      .catch((e: Error) => setStatus({ kind: 'error', message: e.message }))
  }, [])

  const groups = useMemo(() => {
    const byDirection = new Map<string, MappingFileInfo[]>()
    for (const f of files) {
      byDirection.set(f.direction, [...(byDirection.get(f.direction) ?? []), f])
    }
    return [...byDirection.entries()].sort(([a], [b]) => a.localeCompare(b))
  }, [files])

  const parsed = useMemo(() => parse(text), [text])
  const dirty = selected !== null && text !== loaded

  async function open(file: MappingFileInfo) {
    if (dirty && !window.confirm(`Discard unsaved changes to ${selected?.id}?`)) return
    setBusy(true)
    try {
      const read = await api.mapping(file.id)
      setSelected(file)
      setText(read.raw)
      setLoaded(read.raw)
      setStatus(read.status === 'invalid' ? { kind: 'broken', reasons: read.reasons } : { kind: 'idle' })
    } catch (e) {
      setStatus({ kind: 'error', message: (e as Error).message })
    } finally {
      setBusy(false)
    }
  }

  async function save() {
    if (!selected) return
    // The server checks are the source of truth; the client only checks that the text is JSON.
    if (parsed.error) {
      setStatus({ kind: 'error', message: `Not valid JSON: ${parsed.error}` })
      return
    }
    setBusy(true)
    try {
      const result = await api.saveMapping(selected.id, text)
      if (result.status === 'saved') {
        setStatus({ kind: 'saved' })
        setLoaded(text)
        // Show the file as written (two-space JSON). If the re-read fails, keep "Saved" and the text.
        const id = selected.id
        api
          .mapping(id)
          .then((read) => {
            // Skip if the user has typed or switched files since the save.
            if (read.status !== 'ok' || textRef.current !== text || selectedRef.current !== id) return
            setText(read.raw)
            setLoaded(read.raw)
          })
          .catch(() => undefined)
      } else {
        // Keep the user's edit on screen (REQ-19).
        setStatus({ kind: 'refused', reasons: result.reasons })
      }
    } catch (e) {
      setStatus({ kind: 'error', message: (e as Error).message })
    } finally {
      setBusy(false)
    }
  }

  return (
    <div className="columns mapping-editor">
      <section className="pane">
        <h2>Mapping files</h2>
        {groups.map(([direction, list]) => (
          <div key={direction} className="mapping-group">
            <h3>{direction}</h3>
            <ul className="mapping-files">
              {list.map((f) => (
                <li key={f.id}>
                  <button
                    type="button"
                    onClick={() => open(f)}
                    disabled={busy}
                    aria-pressed={selected?.id === f.id}
                    className={selected?.id === f.id ? 'selected' : undefined}
                  >
                    {f.kind} / {f.name}
                  </button>
                </li>
              ))}
            </ul>
          </div>
        ))}
      </section>

      <section className="pane">
        {selected === null ? (
          <>
            <h2>Edit</h2>
            {status.kind === 'error' && <p className="error">{status.message}</p>}
            <p>Pick a file to edit its rules.</p>
          </>
        ) : (
          <>
            <h2>
              {selected.id}
              {dirty ? ' (unsaved)' : ''}
            </h2>
            {status.kind === 'broken' && (
              <>
                <p className="error">This file fails the load-time checks. Fix the text below and save.</p>
                <ReasonList reasons={status.reasons} />
              </>
            )}
            <textarea
              aria-label="Mapping file JSON"
              value={text}
              onChange={(e) => {
                setText(e.target.value)
                if (status.kind === 'saved') setStatus({ kind: 'idle' })
              }}
              spellCheck={false}
            />
            <div className="actions">
              <button type="button" onClick={save} disabled={busy}>
                {busy ? 'Saving…' : 'Save'}
              </button>
              <div aria-live="polite">
                {status.kind === 'saved' && <span className="ok">Saved</span>}
                {status.kind === 'error' && <span className="error">{status.message}</span>}
              </div>
            </div>
            {status.kind === 'refused' && (
              <>
                <p className="error">Not saved: the file on disk keeps its previous content.</p>
                <ReasonList reasons={status.reasons} />
              </>
            )}

            {parsed.value ? (
              <>
                {selected.kind === 'transaction' && (
                  <>
                    <h3>Mounts</h3>
                    <table className="rules">
                      <thead>
                        <tr>
                          <th>segment</th>
                          <th>at</th>
                        </tr>
                      </thead>
                      <tbody>
                        {(Array.isArray(parsed.value.mounts) ? parsed.value.mounts : []).map((m, i) => (
                          <tr key={i}>
                            <td>{String(m?.segment ?? '')}</td>
                            <td>{String(m?.at ?? '')}</td>
                          </tr>
                        ))}
                      </tbody>
                    </table>
                  </>
                )}
                <h3>Rules</h3>
                {Array.isArray(parsed.value.rules) && parsed.value.rules.length > 0 ? (
                  <table className="rules">
                    <thead>
                      <tr>
                        <th>op</th>
                        <th>path</th>
                        <th>to / note</th>
                      </tr>
                    </thead>
                    <tbody>
                      {parsed.value.rules.map((r, i) => (
                        <tr key={i}>
                          <td>{String(r?.op ?? '')}</td>
                          <td>{String(r?.path ?? '')}</td>
                          <td>{String(r?.to ?? r?.note ?? '')}</td>
                        </tr>
                      ))}
                    </tbody>
                  </table>
                ) : (
                  <p>No rules</p>
                )}
              </>
            ) : (
              <p className="error">The text is not valid JSON: {parsed.error}</p>
            )}
          </>
        )}
      </section>
    </div>
  )
}
