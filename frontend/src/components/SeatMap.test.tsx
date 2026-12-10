import { fireEvent, render, screen } from '@testing-library/react';
import { describe, expect, it, vi } from 'vitest';
import { SeatMap } from './SeatMap';

describe('SeatMap', () => {
  it('does not reveal administrator occupancy or designations in the user view', () => {
    render(<SeatMap data={[{ seatId: '1-1', available: false }]} selected={new Set()} />);

    expect(screen.getByRole('button', { name: 'Ряд 1, место 1, недоступно' })).toBeDisabled();
    expect(screen.queryByText(/VIP|организационное|занято:/)).not.toBeInTheDocument();
    expect(screen.queryByRole('button', { name: /Ряд 12А/ })).not.toBeInTheDocument();
  });

  it('renders the optional 12А row only when the event enables it', () => {
    render(
      <SeatMap
        data={[{ seatId: '12А-26', available: true }]}
        selected={new Set()}
        enableAdditionalRow12A
      />,
    );

    expect(screen.getByRole('button', { name: 'Ряд 12А, место 26, свободно' })).toBeInTheDocument();
  });

  it('allows selecting a whole row in designation mode', () => {
    const onRowDesignation = vi.fn();
    render(
      <SeatMap
        data={[{ seatId: '1-1', booked: false, designation: null, userId: null, userName: null }]}
        selected={new Set()}
        admin
        onRowDesignation={onRowDesignation}
      />,
    );

    fireEvent.click(screen.getByRole('button', { name: 'Назначить категорию всему ряду 1' }));
    expect(onRowDesignation).toHaveBeenCalledWith('1');
  });
});
