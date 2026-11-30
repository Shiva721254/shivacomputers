import { ref } from 'vue'
import { messages, type Language, type MessageKey } from './messages'

export const language = ref<Language>((localStorage.getItem('lang') as Language) ?? 'en')

export function t(key: MessageKey): string {
  return messages[language.value][key]
}

export function toggleLanguage(): void {
  language.value = language.value === 'en' ? 'nl' : 'en'
  localStorage.setItem('lang', language.value)
  document.documentElement.lang = language.value
}
