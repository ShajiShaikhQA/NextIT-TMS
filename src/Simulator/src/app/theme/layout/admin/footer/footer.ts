import { Component } from '@angular/core';
import { TranslatePipe } from 'src/app/core/i18n/t.pipe';

@Component({
  selector: 'app-footer',
  imports: [TranslatePipe],
  templateUrl: './footer.html',
  styleUrl: './footer.scss'
})
export class Footer {}
