using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;

namespace DeskTrio {
    sealed class PaperArt {
        readonly List<int> remaining=new List<int>();
        readonly Random random=new Random();
        int last=-1;
        public Bitmap Next(){
            if(remaining.Count==0){
                for(int i=0;i<6;i++)remaining.Add(i);
                for(int i=5;i>0;i--){int j=random.Next(i+1);int v=remaining[i];remaining[i]=remaining[j];remaining[j]=v;}
                if(remaining[5]==last){remaining[5]=remaining[0];remaining[0]=last;}
            }
            last=remaining[remaining.Count-1];remaining.RemoveAt(remaining.Count-1);
            var card=new Bitmap(144,96);
            using(var g=Graphics.FromImage(card)){
                g.SmoothingMode=SmoothingMode.AntiAlias;g.ScaleTransform(1.5f,1.5f);
                switch(last){
                    case 0: // A red umbrella in a shower
                        g.Clear(Color.FromArgb(191,214,222));
                        for(int i=0;i<16;i++){int x=(i*37)%94,y=(i*23)%61;g.DrawLine(Pens.CadetBlue,x,y,x-2,y+5);}
                        g.DrawArc(Pens.SaddleBrown,43,43,8,10,0,180);g.DrawLine(Pens.SaddleBrown,51,26,51,48);
                        g.FillPie(Brushes.IndianRed,23,17,56,39,180,180);break;
                    case 1: // Moonrise over two ridges
                        g.Clear(Color.FromArgb(56,69,98));g.FillEllipse(Brushes.Wheat,62,9,16,16);
                        g.FillPolygon(Brushes.SlateGray,new[]{new Point(0,47),new Point(30,18),new Point(68,49),new Point(96,31),new Point(96,64),new Point(0,64)});
                        g.FillPolygon(Brushes.DarkSlateGray,new[]{new Point(0,54),new Point(24,43),new Point(43,54),new Point(67,37),new Point(96,58),new Point(96,64),new Point(0,64)});break;
                    case 2: // Tangerines on a blue saucer
                        g.Clear(Color.FromArgb(247,223,191));g.FillEllipse(Brushes.CadetBlue,15,32,67,22);
                        g.FillEllipse(Brushes.PapayaWhip,20,34,57,14);g.FillEllipse(Brushes.Chocolate,33,21,23,20);
                        g.FillEllipse(Brushes.Coral,48,27,22,17);g.FillEllipse(Brushes.DarkOliveGreen,38,17,12,5);break;
                    case 3: // A little red house in the snow
                        g.Clear(Color.FromArgb(180,202,216));g.FillEllipse(Brushes.WhiteSmoke,-12,38,115,44);
                        g.FillRectangle(Brushes.IndianRed,36,29,27,20);g.FillPolygon(Brushes.Ivory,new[]{new Point(30,31),new Point(48,14),new Point(69,31)});
                        g.FillRectangle(Brushes.DarkSlateGray,51,36,6,13);g.FillRectangle(Brushes.Bisque,40,34,7,7);break;
                    case 4: // A ball of yarn unraveling
                        g.Clear(Color.FromArgb(215,225,204));g.DrawBezier(Pens.IndianRed,41,40,51,60,81,26,88,46);
                        g.FillEllipse(Brushes.IndianRed,21,15,35,32);
                        for(int i=0;i<4;i++)g.DrawBezier(Pens.MistyRose,26+i*4,21-i,25+i*3,29,33+i*3,39,44+i*2,42-i*2);break;
                    default: // Two koi circling a water lily
                        g.Clear(Color.FromArgb(159,201,201));
                        g.FillPie(Brushes.DarkSeaGreen,5,4,27,15,30,325);
                        g.FillEllipse(Brushes.SeaShell,38,18,27,12);g.FillEllipse(Brushes.Coral,50,18,10,11);
                        g.FillPolygon(Brushes.SeaShell,new[]{new Point(39,24),new Point(31,16),new Point(32,29)});
                        g.FillEllipse(Brushes.DarkOrange,26,39,25,11);
                        g.FillPolygon(Brushes.DarkOrange,new[]{new Point(49,44),new Point(59,38),new Point(57,50)});
                        g.FillEllipse(Brushes.DarkSlateGray,60,21,2,2);g.FillEllipse(Brushes.DarkSlateGray,29,42,2,2);break;
                }
            }
            return card;
        }
    }
}
