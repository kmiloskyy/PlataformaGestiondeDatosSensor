import { Test } from '@nestjs/testing';
import { describe, expect, it, vi } from 'vitest';
import { AppController } from './app.controller.js';
import { AppService } from './app.service.js';

describe('AppController', () => {
  it('identifica la API de Perseo sin escribir en la base', async () => {
    const testDatabase = vi.fn();
    const app = await Test.createTestingModule({
      controllers: [AppController],
      providers: [{ provide: AppService, useValue: { testDatabase } }],
    }).compile();
    const controller = app.get(AppController);

    expect(controller.salud()).toEqual({ servicio: 'Perseo', estado: 'ok' });
    expect(testDatabase).not.toHaveBeenCalled();
  });
});
