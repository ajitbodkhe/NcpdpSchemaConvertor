import type {
  ConversionResult,
  ConvertRequest,
  DetectResult,
  MappingFileInfo,
  MappingRead,
  MappingSave,
  Reason,
  SampleInfo,
} from './types'

async function request<T>(url: string, init?: RequestInit): Promise<T> {
  const response = await fetch(url, init)
  if (!response.ok) {
    throw new Error(`${init?.method ?? 'GET'} ${url} failed: ${response.status} ${response.statusText}`)
  }
  return (await response.json()) as T
}

function post<T>(url: string, body: unknown, signal?: AbortSignal): Promise<T> {
  return request<T>(url, {
    method: 'POST',
    headers: { 'Content-Type': 'application/json' },
    body: JSON.stringify(body),
    signal,
  })
}

function mappingUrl(id: string): string {
  return `/api/mappings/${id.split('/').map(encodeURIComponent).join('/')}`
}

export const api = {
  versions: () => request<string[]>('/api/versions'),
  samples: () => request<SampleInfo[]>('/api/samples'),
  async sample(id: string): Promise<string> {
    const response = await fetch(`/api/samples/${id.split('/').map(encodeURIComponent).join('/')}`)
    if (!response.ok) {
      throw new Error(`GET sample ${id} failed: ${response.status}`)
    }
    return response.text()
  },
  detect: (xml: string, signal?: AbortSignal) => post<DetectResult>('/api/detect', { xml }, signal),
  convert: (body: ConvertRequest) => post<ConversionResult>('/api/convert', body),
  mappings: () => request<MappingFileInfo[]>('/api/mappings'),
  async mapping(id: string): Promise<MappingRead> {
    const response = await fetch(mappingUrl(id))
    if (response.status === 422) {
      const body = (await response.json()) as { reasons: Reason[]; raw: string }
      return { status: 'invalid', raw: body.raw, reasons: body.reasons }
    }
    if (!response.ok) {
      throw new Error(`GET mapping ${id} failed: ${response.status}`)
    }
    return { status: 'ok', raw: await response.text() }
  },
  async saveMapping(id: string, json: string): Promise<MappingSave> {
    const response = await fetch(mappingUrl(id), {
      method: 'PUT',
      headers: { 'Content-Type': 'application/json' },
      body: json,
    })
    if (response.status === 204) return { status: 'saved' }
    if (response.status === 422) {
      const body = (await response.json()) as { reasons: Reason[] }
      return { status: 'invalid', reasons: body.reasons }
    }
    // 500: the edit passed the checks but could not be written; a save error, not a refusal.
    const detail = await response
      .json()
      .then((b: { error?: string }) => b.error)
      .catch(() => undefined)
    throw new Error(`PUT mapping ${id} failed: ${response.status}${detail ? ` (${detail})` : ''}`)
  },
}
