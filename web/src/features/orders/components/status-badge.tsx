import {
  CircleCheck,
  CircleDashed,
  Clock,
  LoaderCircle,
  type LucideIcon,
} from 'lucide-react';

import { Badge } from '@/components/ui/badge';
import { cn } from '@/lib/utils';

import { STATUS_LABELS } from '../lib/status';
import type { OrderStatus } from '../model/order';

const STYLES: Record<OrderStatus, { icon: LucideIcon; className: string }> = {
  Pending: {
    icon: Clock,
    className: 'bg-status-pending text-status-pending-foreground',
  },
  Processing: {
    icon: LoaderCircle,
    className: 'bg-status-processing text-status-processing-foreground',
  },
  Completed: {
    icon: CircleCheck,
    className: 'bg-status-completed text-status-completed-foreground',
  },
};

/** Neutral, so that a step still to come does not look like one already reached. */
const FUTURE = {
  icon: CircleDashed,
  className: 'bg-muted text-muted-foreground',
};

interface StatusBadgeProps {
  status: OrderStatus;
  future?: boolean;
  className?: string;
}

export function StatusBadge({
  status,
  future = false,
  className,
}: StatusBadgeProps) {
  const { icon: Icon, className: colors } = future ? FUTURE : STYLES[status];

  return (
    <Badge className={cn(colors, className)}>
      <Icon aria-hidden />
      {STATUS_LABELS[status]}
    </Badge>
  );
}
