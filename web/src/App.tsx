import { useEffect, useRef, useState } from 'react'
import { api } from './api/client'
import type { ConversionResult, DetectResult, SampleInfo } from './api/types'
import MappingEditor from './MappingEditor'
import { describeReason } from './reasons'

const DETECT_DELAY_MS = 300

type View = 'bench' | 'mappings'

export default function App() {
  const [view, setView] = useState<View>('bench')
  const [samples, setSamples] = useState<SampleInfo[]>([])
  const [versions, setVersions] = useState<string[]>([])
  const [xml, setXml] = useState('')
  const [target, setTarget] = useState('')
  const [detected, setDetected] = useState<DetectResult | null>(null)
  const [result, setResult] = useState<ConversionResult | null>(null)
  const [busy, setBusy] = useState(false)
  const [error, setError] = useState<string | null>(null)
  const [detectError, setDetectError] = useState<string | null>(null)
  // Incremented on every input change; a convert response for an older input is ignored.
  const inputRevision = useRef(0)

  useEffect(() => {
    api.samples().then(setSamples).catch((e: Error) => setError(e.message))
    api.versions().then(setVersions).catch((e: Error) => setError(e.message))
  }, [])

  // Detect source version and transaction whenever the input changes (REQ-17, REQ-26).
  useEffect(() => {
    inputRevision.current += 1
    setDetected(null)
    if (xml.trim() === '') {
      setDetectError(null)
      return
    }
    const controller = new AbortController()
    const timer = setTimeout(() => {
      api
        .detect(xml, controller.signal)
        .then((d) => {
          setDetected(d)
          setDetectError(null)
        })
        .catch((e: Error) => {
          if (e.name === 'AbortError') return
          setDetected(null)
          setDetectError(e.message)
        })
    }, DETECT_DELAY_MS)
    return () => {
      clearTimeout(timer)
      controller.abort()
    }
  }, [xml])

  async function loadSample(id: string) {
    setError(null)
    try {
      setXml(await api.sample(id))
      setResult(null)
    } catch (e) {
      setError((e as Error).message)
    }
  }

  async function convert() {
    const revision = inputRevision.current
    setBusy(true)
    setError(null)
    try {
      const response = await api.convert(target ? { xml, targetVersion: target } : { xml })
      if (revision === inputRevision.current) setResult(response)
    } catch (e) {
      if (revision === inputRevision.current) setError((e as Error).message)
    } finally {
      setBusy(false)
    }
  }

  return (
    <main>
      <h1>NCPDP SCRIPT converter</h1>

      <nav className="views" aria-label="Views">
        <button type="button" aria-pressed={view === 'bench'} onClick={() => setView('bench')}>
          Test bench
        </button>
        <button type="button" aria-pressed={view === 'mappings'} onClick={() => setView('mappings')}>
          Mappings
        </button>
      </nav>

      {/* Both views stay mounted, so switching keeps the input and any unsaved edit. */}
      <div hidden={view !== 'mappings'}>
        <MappingEditor />
      </div>

      <div hidden={view !== 'bench'}>
        <section aria-label="Samples" className="samples">
          <span>Samples:</span>
          {samples.map((s) => (
            <button key={s.id} type="button" onClick={() => loadSample(s.id)} title={s.id}>
              {s.version} / {s.fileName}
            </button>
          ))}
        </section>

        <div className="columns">
          <section className="pane">
            <h2>Input</h2>
            <textarea
              aria-label="Input XML"
              value={xml}
              onChange={(e) => {
                setXml(e.target.value)
                setResult(null)
              }}
              spellCheck={false}
              placeholder="Paste a SCRIPT message or pick a sample"
            />
            <div className="detected" aria-live="polite">
              <span>Source: {detected?.sourceVersion ?? '—'}</span>
              <span>Transaction: {detected?.transaction ?? '—'}</span>
            </div>
            {detectError && <p className="error">{detectError}</p>}
            {detected && detected.reasons.length > 0 && (
              <ul className="reasons">
                {detected.reasons.map((r, i) => (
                  <li key={i}>
                    <strong>{r.code}</strong>: {describeReason(r)}
                  </li>
                ))}
              </ul>
            )}
            <div className="actions">
              <label>
                Target{' '}
                <select value={target} onChange={(e) => setTarget(e.target.value)}>
                  <option value="">default (other version)</option>
                  {versions.map((v) => (
                    <option key={v} value={v}>
                      {v}
                    </option>
                  ))}
                </select>
              </label>
              <button type="button" onClick={convert} disabled={busy || xml.trim() === ''}>
                {busy ? 'Converting…' : 'Convert'}
              </button>
            </div>
          </section>

          <section className="pane">
            <h2>Output</h2>
            {error && <p className="error">{error}</p>}
            {result?.outcome === 'converted' && (
              <>
                <p className="ok">
                  Converted {result.sourceVersion} → {result.targetVersion} ({result.transaction})
                </p>
                <pre className="xml">{result.xml}</pre>
                <h3>Warnings</h3>
                {result.warnings.length === 0 ? (
                  <p>No warnings</p>
                ) : (
                  <ul>
                    {result.warnings.map((w, i) => (
                      <li key={i}>
                        <strong>{w.code}</strong> {w.path}: {w.message}
                      </li>
                    ))}
                  </ul>
                )}
              </>
            )}
            {result?.outcome === 'cannotConvert' && (
              <>
                <p className="error">Can not convert</p>
                <ul className="reasons">
                  {result.reasons.map((r, i) => (
                    <li key={i}>
                      <strong>{r.code}</strong>: {describeReason(r)}
                    </li>
                  ))}
                </ul>
                {result.xml && (
                  <>
                    <h3>Error message</h3>
                    <pre className="xml" aria-label="Error message XML">
                      {result.xml}
                    </pre>
                  </>
                )}
              </>
            )}
          </section>
        </div>
      </div>
    </main>
  )
}
