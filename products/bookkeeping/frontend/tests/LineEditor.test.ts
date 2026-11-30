import { mount } from '@vue/test-utils'
import { describe, expect, it } from 'vitest'
import LineEditor from '../src/components/LineEditor.vue'

describe('LineEditor', () => {
  it('shows live totals including VAT', () => {
    const lines = [{ description: 'Repair', amount: '100', vatCode: 'sales_21' }]
    const wrapper = mount(LineEditor, { props: { modelValue: lines, kind: 'sales', errors: {} } })
    const text = wrapper.find('.totals').text().replace(/\s/g, ' ')
    expect(text).toContain('121,00')
  })
})
