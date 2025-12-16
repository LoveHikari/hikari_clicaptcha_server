using System.Text;
using SkiaSharp;

namespace WebApplication1
{
    public class CliCaptcha
    {

        private readonly Random _rnd = new(Random.Shared.Next());
        private readonly string[] _bgImages = new[]
        {
            "image/1.jpg",
            "image/2.jpg",
            "image/3.jpg"
        };
        private readonly string _fontPath = "font/SourceHanSansCN-Normal.ttf"; // 确保字体存在

        public CliCaptcha()
        {

        }

        private string RandomBgImage() => _bgImages[_rnd.Next(_bgImages.Length)];

        /// <summary>
        /// 生成验证码图片
        /// </summary>
        /// <returns>输出的 cookie 值（4个正确汉字）,JPEG 字节数组</returns>
        public CaptchaInfo Create()
        {
            string bgPath = RandomBgImage();
            var allChars = GenerateRandomChinese(8);

            using var original = SKBitmap.Decode(bgPath);
            using var surface = SKSurface.Create(new SKImageInfo(original.Width, original.Height));
            var canvas = surface.Canvas;
            canvas.DrawBitmap(original, 0, 0);

            using var tf = SKTypeface.FromFile(_fontPath);
            var textItems = new List<TextItem>();

            foreach (var ch in allChars)
            {
                float fontSize = _rnd.Next(15, 31);
                using var paint = new SKPaint();
                paint.IsAntialias = true;
                using var font = new SKFont();
                font.Typeface = tf;
                font.Size = fontSize;
                font.Hinting = SKFontHinting.Full;
                // 正确测量文字尺寸
                var chars = new Char[ch];
                // 转换为 ReadOnlySpan<byte>
                ReadOnlySpan<char> readOnlySpan = new ReadOnlySpan<char>(chars, 0, chars.Length);
                font.MeasureText(readOnlySpan, out var bounds, paint);


                float w = bounds.Width;
                float h = bounds.Height;

                var (x, y) = GetNonOverlappingPosition(textItems, original.Width, original.Height, w, h);

                textItems.Add(new TextItem
                {
                    Text = ch.ToString(),
                    Size = fontSize,
                    X = x,
                    Y = y + h, // SkiaSharp 的 Y 是基线，所以最终 Y = 基线 + 高度
                    Width = w,
                    Height = h
                });
            }

            // 绘制文字 + 阴影
            foreach (var item in textItems)
            {
                using var paint = new SKPaint();
                paint.IsAntialias = true;

                // 取文字中心点颜色
                int cx = Math.Clamp((int)(item.X + item.Width / 2), 0, original.Width - 1);
                int cy = Math.Clamp((int)(item.Y - item.Height / 2), 0, original.Height - 1);
                var pixel = original.GetPixel(cx, cy);
                var textColor = pixel;

                // 对比度高的阴影颜色
                bool isDark = (pixel.Red * 0.299 + pixel.Green * 0.587 + pixel.Blue * 0.114) > 120;
                var shadowColor = isDark ? SKColors.Black : SKColors.White;

                float baseX = item.X;
                float baseY = item.Y; // 基线位置

                // 8方向阴影
                var offsets = new (float dx, float dy)[]
                {
                    (1, 0), (-1, 0), (0, 1), (0, -1),
                    (1, 1), (1, -1), (-1, -1), (-1, 1)
                };
                foreach (var off in offsets)
                {
                    canvas.DrawText(item.Text, baseX + off.dx, baseY + off.dy, SKTextAlign.Center, new SKFont()
                    {
                        Typeface = tf,
                        Size = item.Size
                    }, new SKPaint
                    {
                        Color = shadowColor.WithAlpha(180),
                        IsAntialias = true
                    });
                }

                // 正文
                paint.Color = textColor;
                canvas.DrawText(item.Text, baseX, baseY, SKTextAlign.Center, new SKFont()
                {
                    Typeface = tf,
                    Size = item.Size
                }, paint);
            }

            // 只保留后4个作为正确答案（和原 PHP 完全一致）
            var correctItems = textItems.Skip(4).ToList();

            using var image = surface.Snapshot();
            using var data = image.Encode(SKEncodedImageFormat.Jpeg, 95);
            var captchaInfo = new CaptchaInfo
            {
                Image = data.ToArray(),
                CorrectTexts = correctItems,
                ImageWidth = original.Width,
                ImageHeight = original.Height,

            };
            return captchaInfo;
        }

        /// <summary>
        /// 验证点击坐标（前端传的格式：x1,y1-x2,y2-x3,y3-x4,y4;350;200）
        /// </summary>
        /// <param name="captcha"></param>
        /// <param name="clickInfo">前端传的格式：x1,y1-x2,y2-x3,y3-x4,y4;350;200</param>
        /// <param name="removeSession"></param>
        /// <returns></returns>
        public bool Check(CaptchaInfo captcha, string clickInfo)
        {
            if (string.IsNullOrEmpty(clickInfo)) return false;

            var parts = clickInfo.Split(';');
            if (parts.Length != 3) return false;
            if (!int.TryParse(parts[1], out int clientW)) return false;
            if (!int.TryParse(parts[2], out int clientH)) return false;

            var xyStr = parts[0];
            var points = xyStr.Split('-');
            if (points.Length != 4) return false;

            //var session = _httpContextAccessor.HttpContext!.Session;
            //if (!session.TryGetValue("clicaptcha_info", out var data))
            //    return false;

            //var infoJson = Encoding.UTF8.GetString(data);
            //var captcha = System.Text.Json.JsonSerializer.Deserialize<CaptchaInfo>(infoJson);
            if (captcha?.CorrectTexts == null || captcha.CorrectTexts.Count != 4)
                return false;

            float scaleX = (float)clientW / captcha.ImageWidth;
            float scaleY = (float)clientH / captcha.ImageHeight;

            for (int i = 0; i < 4; i++)
            {
                var xy = points[i].Split(',');
                if (xy.Length != 2) return false;
                if (!float.TryParse(xy[0], out float cx) || !float.TryParse(xy[1], out float cy))
                    return false;

                float realX = cx / scaleX;
                float realY = cy / scaleY;

                var target = captcha.CorrectTexts[i];

                // 容错 ±12px（可自行调整）
                const float tolerance = 12f;
                if (realX < target.X - tolerance || realX > target.X + target.Width + tolerance ||
                    realY < target.Y - target.Height - tolerance || realY > target.Y + tolerance)
                {
                    return false;
                }
            }

            //if (removeSession)
            //    session.Remove("clicaptcha_info");

            return true;
        }

        #region 私有工具方法

        private string GenerateRandomChinese(int count)
        {
            var sb = new StringBuilder();
            const string source = "们以我到他会作时要动国产的一是工就年阶义发成部民可出能方进在了不和有大这主中人上为来分生对于学下级地个用同行面说种过命度革而多子后自社加小机也经力线本电高量长党得实家定深法表着水理化争现所二起政三好十战无农使性前等反体合斗路图把结第里正新开论之物从当两些还天资事队批点育重其思与间内去因件日利相由压员气业代全组数果期导平各基或月毛然如应形想制心样干都向变关问比展那它最及外没看治提五解系林者米群头意只明四道马认次文通但条较克又公孔领军流入接席位情运器并飞原油放立题质指建区验活众很教决特此常石强极土少已根共直团统式转别造切九你取西持总料连任志观调七么山程百报更见必真保热委手改管处己将修支识病象几先老光专什六型具示复安带每东增则完风回南广劳轮科北打积车计给节做务被整联步类集号列温装即毫知轴研单色坚据速防史拉世设达尔场织历花受求传口断况采精金界品判参层止边清至万确究书术状厂须离再目海交权且儿青才证低越际八试规斯近注办布门铁需走议县兵固除般引齿千胜细影济白格效置推空配刀叶率述今选养德话查差半敌始片施响收华觉备名红续均药标记难存测士身紧液派准斤角降维板许破述技消底床田势端感往神便贺村构照容非搞亚磨族火段算适讲按值美态黄易彪服早班麦削信排台声该击素张密害侯草何树肥继右属市严径螺检左页抗苏显苦英快称坏移约巴材省黑武培著河帝仅针怎植京助升王眼她抓含苗副杂普谈围食射源例致酸旧却充足短划剂宣环落首尺波承粉践府鱼随考刻靠够满夫失包住促枝局菌杆周护岩师举曲春元超负砂封换太模贫减阳扬江析亩木言球朝医校古呢稻宋听唯输滑站另卫字鼓刚写刘微略范供阿块某功套友限项余倒卷创律雨让骨远帮初皮播优占死毒圈伟季训控激找叫云互跟裂粮粒母练塞钢顶策双留误础吸阻故寸盾晚丝女散焊功株亲院冷彻弹错散商视艺灭版烈零室轻血倍缺厘泵察绝富城冲喷壤简否柱李望盘磁雄似困巩益洲脱投送奴侧润盖挥距触星松送获兴独官混纪依未突架宽冬章湿偏纹吃执阀矿寨责熟稳夺硬价努翻奇甲预职评读背协损棉侵灰虽矛厚罗泥辟告卵箱掌氧恩爱停曾溶营终纲孟钱待尽俄缩沙退陈讨奋械载胞幼哪剥迫旋征槽倒握担仍呀鲜吧卡粗介钻逐弱脚怕盐末阴丰雾冠丙街莱贝辐肠付吉渗瑞惊顿挤秒悬姆烂森糖圣凹陶词迟蚕亿矩康遵牧遭幅园腔订香肉弟屋敏恢忘编印蜂急拿扩伤飞露核缘游振操央伍域甚迅辉异序免纸夜乡久隶缸夹念兰映沟乙吗儒杀汽磷艰晶插埃燃欢铁补咱芽永瓦倾阵碳演威附牙芽永瓦斜灌欧献顺猪洋腐请透司危括脉宜笑若尾束壮暴企菜穗楚汉愈绿拖牛份染既秋遍锻玉夏疗尖殖井费州访吹荣铜沿替滚客召旱悟刺脑措贯藏敢令隙炉壳硫煤迎铸粘探临薄旬善福纵择礼愿伏残雷延烟句纯渐耕跑泽慢栽鲁赤繁境潮横掉锥希池败船假亮谓托伙哲怀割摆贡呈劲财仪沉炼麻罪祖息车穿货销齐鼠抽画饲龙库守筑房歌寒喜哥洗蚀废纳腹乎录镜妇恶脂庄擦险赞钟摇典柄辩竹谷卖乱虚桥奥伯赶垂途额壁网截野遗静谋弄挂课镇妄盛耐援扎虑键归符庆聚绕摩忙舞遇索顾胶羊湖钉仁音迹碎伸灯避泛亡答勇频皇柳哈揭甘诺概宪浓岛袭谁洪谢炮浇斑讯懂灵蛋闭孩释乳巨徒私银伊景坦累匀霉杜乐勒隔弯绩招绍胡呼痛峰零柴簧午跳居尚丁秦稍追梁折耗碱殊岗挖氏刃剧堆赫荷胸衡勤膜篇登驻案刊秧缓凸役剪川雪链渔啦脸户洛孢勃盟买杨宗焦赛旗滤硅炭股坐蒸凝竟陷枪黎救冒暗洞犯筒您宋弧爆谬涂味津臂障褐陆啊健尊豆拔莫抵桑坡缝警挑污冰柬嘴啥饭塑寄赵喊垫丹渡耳刨虎笔稀昆浪萨茶滴浅拥穴覆伦娘吨浸袖珠雌妈紫戏塔锤震岁貌洁剖牢锋疑霸闪埔猛诉刷狠忽灾闹乔唐漏闻沈熔氯荒茎男凡抢像浆旁玻亦忠唱蒙予纷捕锁尤乘乌智淡允叛畜俘摸锈扫毕璃宝芯爷鉴秘净蒋钙肩腾枯抛轨堂拌爸循诱祝励肯酒绳穷塘燥泡袋朗喂铝软渠颗惯贸粪综墙趋彼届墨碍启逆卸航衣孙龄岭骗休借";

            for (int i = 0; i < count; i++)
            {
                int idx = _rnd.Next(source.Length);
                sb.Append(source[idx]);
            }
            return sb.ToString();
        }

        private (float x, float y) GetNonOverlappingPosition(List<TextItem> existing, int imgW, int imgH, float textWidth, float textHeight, int margin = 15)  // 增加边距，防止贴边太丑
        {
            const int maxTries = 500;

            for (int i = 0; i < maxTries; i++)
            {
                // 关键修复：X 和 Y 的随机范围必须预留文字宽高 + 边距
                float x = _rnd.Next(margin, imgW - (int)textWidth - margin);
                float y = _rnd.Next(margin + (int)textHeight, imgH - margin);  // 基线Y，从文字高度以上开始

                // 检查是否与其他已有文字重叠（增加一点间距更美观）
                bool overlap = false;
                foreach (var e in existing)
                {
                    if (x + textWidth + 10 >= e.X &&
                        e.X + e.Width + 10 >= x &&
                        y + 10 >= e.Y - e.Height &&
                        e.Y + 10 >= y - textHeight)
                    {
                        overlap = true;
                        break;
                    }
                }

                if (!overlap)
                    return (x, y);
            }

            // 实在放不下就尽量靠左上放（不会出界）
            return (
                Math.Clamp(_rnd.Next(margin, imgW - (int)textWidth - margin), margin, imgW - (int)textWidth - margin),
                Math.Clamp(_rnd.Next(margin + (int)textHeight, imgH - margin), margin + (int)textHeight, imgH - margin)
            );
        }

        #endregion
    }

    public class TextItem
    {
        public string Text { get; set; }
        public float Size { get; set; }
        public float X { get; set; }
        public float Y { get; set; }
        public float Width { get; set; }
        public float Height { get; set; }
    }

    public class CaptchaInfo
    {
        public List<TextItem> CorrectTexts { get; set; } = new();
        public int ImageWidth { get; set; }
        public int ImageHeight { get; set; }
        public byte[] Image { get; set; }
    }

}