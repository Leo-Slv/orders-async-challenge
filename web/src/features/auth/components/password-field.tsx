'use client';

import { type ComponentProps, useState } from 'react';

import { TextField } from '@/components/text-field';

type PasswordFieldProps = Omit<
  ComponentProps<typeof TextField>,
  'type' | 'action' | 'className'
>;

export function PasswordField(props: PasswordFieldProps) {
  const [visible, setVisible] = useState(false);
  const action = visible ? 'Ocultar' : 'Mostrar';

  return (
    <TextField
      {...props}
      type={visible ? 'text' : 'password'}
      className="pr-22"
      action={
        <button
          type="button"
          aria-label={`${action} senha`}
          aria-controls={props.id}
          onClick={() => setVisible(!visible)}
          className="absolute top-1 right-1 h-9 rounded-md px-3 text-sm font-semibold text-primary hover:text-primary-hover"
        >
          {action}
        </button>
      }
    />
  );
}
