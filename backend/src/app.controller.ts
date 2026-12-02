import { Controller, Get } from '@nestjs/common';
import { AppService } from './app.service';

@Controller()
export class AppController {
  constructor(private readonly appService: AppService) {}

  @Get('salud')
  salud() {
    return { servicio: 'PolarSense', estado: 'ok' };
  }

  @Get('test-db')
  testDb() {
    return this.appService.testDatabase();
  }
}
