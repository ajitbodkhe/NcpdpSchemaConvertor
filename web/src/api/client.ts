import type { ConversionResult, ConvertRequest, DetectResult, SampleInfo } from './types'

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
}
