import { ApiError } from '@/lib/http/api-error';

const MESSAGES = new Map<string, string>([
  [
    'network_error',
    'Não foi possível conectar à API. Verifique se ela está em execução.',
  ],
  ['timeout', 'A API demorou demais para responder.'],
  ['invalid_response', 'A API devolveu uma resposta inesperada.'],
  ['internal_error', 'Ocorreu uma falha na API.'],
  ['validation_error', 'A API recusou os dados enviados.'],
  ['order_not_found', 'Pedido não encontrado.'],
  ['unauthenticated', 'Sua sessão terminou. Entre de novo.'],
  ['session_expired', 'Sua sessão terminou. Entre de novo.'],
  ['invalid_credentials', 'E-mail ou senha incorretos.'],
  ['email_already_registered', 'Já existe uma conta com este e-mail.'],
  [
    'login_rate_limited',
    'Foram feitas muitas tentativas com este e-mail. Aguarde 5 minutos e tente de novo.',
  ],
  [
    'assistant_failed',
    'O assistente não conseguiu responder. Tente de novo em instantes.',
  ],
  [
    'assistant_timeout',
    'O assistente demorou demais para responder. Tente de novo em instantes.',
  ],
  [
    'assistant_rate_limited',
    'Foram feitas muitas perguntas em pouco tempo. Aguarde um minuto e tente de novo.',
  ],
  ['assistant_unavailable', 'O assistente foi desativado.'],
]);

export function getErrorMessage(error: unknown): string {
  return (
    (error instanceof ApiError && MESSAGES.get(error.code)) ||
    'Ocorreu um erro inesperado.'
  );
}
