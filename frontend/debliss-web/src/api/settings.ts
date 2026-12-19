import { request } from './client.ts'
import type { SaveTaxSettingsRequest, TaxSettings } from './contracts.ts'

/** The salon's tax configuration; every role reads it, only the owner writes it. */
export function getTaxSettings(): Promise<TaxSettings> {
  return request('GET', '/settings/tax')
}

/** Saves the tax configuration; the API rejects non-owner sessions with 403. */
export function updateTaxSettings(body: SaveTaxSettingsRequest): Promise<TaxSettings> {
  return request('PUT', '/settings/tax', body)
}

/** The reception WhatsApp number behind the website and app WhatsApp links. */
export interface ContactSettings {
  whatsAppNumber: string | null
}

export function getContactSettings(): Promise<ContactSettings> {
  return request('GET', '/settings/contact')
}

/** Owner only; an empty number hides the WhatsApp links. */
export function updateContactSettings(body: ContactSettings): Promise<ContactSettings> {
  return request('PUT', '/settings/contact', body)
}
