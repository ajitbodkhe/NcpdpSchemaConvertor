// Mirrors the API contract (_bmad-output/epic-newrx-converter/arch-epic-newrx-converter/contract.yaml).

export type Outcome = 'converted' | 'cannotConvert'

export type ReasonCode =
  | 'MalformedXml'
  | 'UnsupportedVersion'
  | 'InconsistentVersion'
  | 'InputSchemaInvalid'
  | 'NoMapping'
  | 'ConfigInvalid'
  | 'OutputSchemaInvalid'

export interface Warning {
  code: 'ElementDropped'
  path: string
  message: string
}

export interface Reason {
  code: ReasonCode
  message: string
  line: number | null
  column: number | null
  path: string | null
  file: string | null
  rule: string | null
}

export interface ConvertRequest {
  xml: string
  targetVersion?: string
}

export interface ConversionResult {
  outcome: Outcome
  sourceVersion: string | null
  targetVersion: string
  transaction: string | null
  xml: string | null
  warnings: Warning[]
  reasons: Reason[]
}

export interface DetectResult {
  sourceVersion: string | null
  transaction: string | null
  reasons: Reason[]
}

export interface SampleInfo {
  id: string
  version: string
  fileName: string
}

export type MappingKind = 'segment' | 'transaction'

export interface MappingFileInfo {
  id: string
  direction: string
  kind: MappingKind
  name: string
}

export interface Rule {
  op: 'rename' | 'drop'
  path: string
  to?: string
  note?: string
}

export interface SegmentFile {
  segment: string
  rules: Rule[]
}

export interface TransactionFile {
  transaction: string
  mounts: { segment: string; at: string }[]
  rules: Rule[]
}

/** GET /api/mappings/{id}: ok with the file text, or 422 with the reasons and the raw text (REQ-18). */
export type MappingRead =
  | { status: 'ok'; raw: string }
  | { status: 'invalid'; raw: string; reasons: Reason[] }

/** PUT /api/mappings/{id}: 204 saved, or 422 refused with reasons (REQ-19, REQ-20). */
export type MappingSave = { status: 'saved' } | { status: 'invalid'; reasons: Reason[] }
