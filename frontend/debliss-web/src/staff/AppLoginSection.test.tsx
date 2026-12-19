import { render, screen } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { beforeEach, describe, expect, it, vi } from 'vitest'
import { ApiError } from '../api/client.ts'
import { disableStaffAppAccess, getStaffAppAccess, saveStaffAppAccess } from '../api/staff.ts'
import type { StaffAppAccess } from '../api/contracts.ts'
import { AppLoginSection } from './AppLoginSection.tsx'

vi.mock('../api/staff.ts', () => ({
  getStaffAppAccess: vi.fn(),
  saveStaffAppAccess: vi.fn(),
  disableStaffAppAccess: vi.fn(),
}))

const none: StaffAppAccess = { hasLogin: false, isEnabled: false, email: null, lastLoginAt: null }
const enabled: StaffAppAccess = { hasLogin: true, isEnabled: true, email: 'mona@debliss.example', lastLoginAt: null }

describe('AppLoginSection', () => {
  beforeEach(() => {
    vi.clearAllMocks()
  })

  it('creates a login and shows the details to hand over once', async () => {
    const user = userEvent.setup()
    vi.mocked(getStaffAppAccess).mockResolvedValueOnce(none).mockResolvedValue(enabled)
    vi.mocked(saveStaffAppAccess).mockResolvedValue(enabled)

    render(<AppLoginSection staffId="s1" defaultEmail="mona@debliss.example" />)
    await user.click(await screen.findByRole('button', { name: 'Create app login' }))

    const password = (screen.getByLabelText('Temporary password') as HTMLInputElement).value
    expect(password).toHaveLength(12)
    expect(screen.getByLabelText('Sign-in email')).toHaveValue('mona@debliss.example')

    await user.click(screen.getByRole('button', { name: 'Create login' }))

    expect(saveStaffAppAccess).toHaveBeenCalledWith('s1', { email: 'mona@debliss.example', password })
    expect(await screen.findByText(password)).toBeInTheDocument()
    expect(await screen.findByText('Can sign in')).toBeInTheDocument()
  })

  it('shows the server message beside the field that failed', async () => {
    const user = userEvent.setup()
    vi.mocked(getStaffAppAccess).mockResolvedValue(none)
    vi.mocked(saveStaffAppAccess).mockRejectedValue(
      new ApiError(400, { title: 'Invalid', status: 400, errors: { email: ['Another account already uses this email.'] } }),
    )

    render(<AppLoginSection staffId="s1" defaultEmail="taken@debliss.example" />)
    await user.click(await screen.findByRole('button', { name: 'Create app login' }))
    await user.click(screen.getByRole('button', { name: 'Create login' }))

    expect(await screen.findByText('Another account already uses this email.')).toBeInTheDocument()
  })

  it('asks before switching a login off', async () => {
    const user = userEvent.setup()
    vi.mocked(getStaffAppAccess).mockResolvedValue(enabled)
    vi.mocked(disableStaffAppAccess).mockResolvedValue({ ...enabled, isEnabled: false })

    render(<AppLoginSection staffId="s1" defaultEmail={null} />)
    await user.click(await screen.findByRole('button', { name: 'Switch off' }))
    expect(disableStaffAppAccess).not.toHaveBeenCalled()

    const confirm = screen.getAllByRole('button', { name: 'Switch off' }).at(-1)!
    await user.click(confirm)
    expect(disableStaffAppAccess).toHaveBeenCalledWith('s1')
  })
})
