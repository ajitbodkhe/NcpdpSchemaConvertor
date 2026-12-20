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
