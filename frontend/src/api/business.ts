import { apiRequest } from './http'

export type BusinessProfile = {
  id: number
  name: string
  vatNumber?: string | null
  registrationNumber: string | null
  email: string | null
  phone: string | null
  address: string | null
}
export type BusinessInput = Omit<BusinessProfile, 'id'>
export type BusinessState = { profile: BusinessProfile | null; currency: string }
export const getBusiness = () => apiRequest<BusinessState>('/api/business')
export const saveBusiness = (input: BusinessInput) => apiRequest<BusinessState>('/api/business', {
  method: 'PUT', headers: { 'Content-Type': 'application/json' },
  body: JSON.stringify({ ...input, email: input.email?.trim() || null }),
})
