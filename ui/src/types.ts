export interface Text2 { de: string; en: string }
export interface Option { value: string; de: string; en: string }
export interface ParamDef { name: string; type: string; label: Text2; required: boolean; default: string; options?: Option[]; when?: string }
export type Shape = 'step' | 'if' | 'elseIf' | 'else' | 'loop' | 'switch' | 'case' | 'default' | 'region' | 'onError' | 'label' | 'comment';
export interface ActionDef { id: string; group: string; name: Text2; about: Text2; shape: Shape; params: ParamDef[]; outputs: { name: string; label: Text2 }[]; keywords: string; risky: boolean }
export interface GroupDef { id: string; name: Text2; icon: string }
export interface ErrorPolicy { retries: number; retryDelay: number; mode: 'stop' | 'continue' | 'goto' | 'subflow'; target?: string }
export interface Step { id: string; action: string; disabled?: boolean; params: Record<string, string>; outputs?: Record<string, string>; onError?: ErrorPolicy; children?: Step[] }
export interface FlowVar { name: string; direction: 'in' | 'out' | 'inout'; default: string; description: string; sensitive: boolean }
export interface Subflow { name: string; steps: Step[] }
export interface Flow { format: number; name: string; description: string; variables: FlowVar[]; subflows: Subflow[] }
export interface UiElement { id: string; name: string; kind: 'desktop' | 'web' | 'sap'; selector: string }
export interface Issue { level: 'error' | 'warn'; subflow: string; stepId: string; param?: string; message: string }
export interface FlowInfo { name: string; description: string; steps: number; modified: string }
export interface Settings { language: 'de' | 'en'; theme: 'system' | 'light' | 'dark'; stepDelayMs: number; keepInTray: boolean; updates: { mode: 'unasked' | 'on' | 'off'; skipped: string }; agents: { enabled: boolean; level: 'build' | 'ask' | 'free' }; ai: { provider: string; url: string; model: string; stepwise: boolean; online: string; models: Record<string, string>; ownUrl: string; ownStepwise: boolean } }
export interface UpdateState { can: boolean; locked: boolean; stage: 'idle' | 'checking' | 'found' | 'loading' | 'ready' | 'restarting'; version?: string; percent: number; checked?: string }
export interface Trigger { id: string; flow: string; kind: 'schedule' | 'file' | 'hotkey' | 'start'; enabled: boolean; cron: string; folder: string; pattern: string; changed: boolean; hotkey: string }
export interface TriggerInfo { trigger: Trigger; next?: string; problem?: string }
export interface AgentRequest { id: string; kind: 'run' | 'trigger' | 'change' | 'delete' | 'look'; agent: string; flow: string; notes: { action: string; text: string; risky: boolean; flow?: string }[]; rest: string[]; calls: string[]; dynamic: boolean; inputs: Record<string, string>; trigger?: Trigger; canRemember: boolean }
export interface PastRun { flow: string; at: string; ms: number; state: 'ok' | 'failed' | 'stopped' | 'missed'; error?: string; errorStep?: string; reason: string }
export interface AiMessage { id: string; system: string; user: string; target: string; external: boolean }
export interface Hit { chapter: string; slug: string; title: string; in: string }
export interface AiReply { found: boolean; text: string; places: Hit[] }
export interface AiAnswer { text: string; variables: FlowVar[]; steps: Step[]; notes: string[]; risky: boolean; edited?: Flow }
export interface Preview { type: string; text: string; columns?: string[]; rows?: string[][]; total?: number }
export interface LogLine { kind: string; step?: string; text?: string; level: string; ms: number; subflow?: string; at: string }
