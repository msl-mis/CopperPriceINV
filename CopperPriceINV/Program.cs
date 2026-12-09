using System;
using System.Collections.Generic;
using System.Configuration;
using System.Data;
using System.Data.SqlClient;
using System.Globalization;
using System.Net.Mail;

namespace CopperPriceINV
{
    struct Values
    {
        public string vqtycal;
        public double vqtysum;
    }
    internal class Program
    {
        static String asp_id = "";                     //產品編號(材料名)
        static String asp_type = "";                   //產品類型
        static String asp_name = "";                   //材料單
        static String asp_um = "";                     //單位
        static Double asp_purprice = 0;                //單價
        static Double asp_standprice = 0;              //
        static String asp_vendorid = "";               //廠商
        static String asp_currency = "";               //幣種
        static String asp_czf = "";                    //參照法
        static Double asp_tjjz = 0;                    //
        static String asp_area = "";                   //
        static Double asp_safeqty = 0;                 //一年內已成交數量
        static Double asp_weight = 0;                  //
        static Double asp_purleadtime = 0;             //
        static Double asp_makeleadtime = 0;            //
        static String asp_location = "";               //
        static Double asp_purchprice = 0;              //數量計算式
        static String asp_purcurrency = "";            //
        static int asp_dummyflag = 0;                  //控管材料
        static String asp_pricecal = "";               //火車頭單價計算式
        static String asp_vendormaterialno = "";       //品號
        static String asp_spec = "";                   //規格
        static String asp_line = "";                   //越南運費check
        static String asp_od = "";                     //審核+越南材料check
        static String asp_multinum = "";               //同品號
        static Double asp_vnweight = 0;                //越南運費-重量
        static Double asp_vnpcs = 0;                   //越南運費-數量
        static String asp_lengum = "";                 //安規線材check
        static String asp_oddate = "";                 //審核日期
        static String asp_oduser = "";                 //審核者
        static String oddate = "";                     //審核日期
        static String oduser = "";                     //審核者

        const string ASP_ID = "銅桿OD2.6mm/kg/庫存";   //火車頭材料名

        //資料庫連線改由 App.config 設定 (CopperPriceINV.exe.config)
        //appSettings 的 Database 填 Price(正式區) 或 PriceTest(測試區),不用重新編譯即可切換
        static readonly String strSQLConnection =
            ConfigurationManager.ConnectionStrings[ConfigurationManager.AppSettings["Database"] ?? "Price"].ConnectionString;

        static void Main(string[] args)
        {
            try
            {
                //先設定登錄系統名稱=系統更新 FOR 火車頭 輸入者
                DoExecuteNonQuery("update wus set wus_name = '系統更新' from wus where wus_computername = host_name()");

                Double dblSettingPrice = GetCopperPrice();    //取得銅設定價格
                GetAsp(ASP_ID);                               //取得asp參數
                if (asp_od.StartsWith("Y"))                   //審核日期.審核者
                {
                    oddate = asp_oddate;
                    oduser = asp_oduser;
                }
                else
                {
                    oddate = "";
                    oduser = "";
                }
                asp_purprice = Convert.ToDouble(dblSettingPrice.ToString("#0.00"));      //輸入火車頭的銅價取2位
                asp_pricecal = asp_purprice.ToString();                                  //銅價火車頭單價計算式=單價
                DoUpdate_asp();                     //更新asp資料
                DoUpdate_asp_od();                  //更新審核+越南材料check
                DoUpdate_asp_line();                //更新越南運費計重
                DoUpdate_asp_lengum();              //線材材料UL標記
                DoCheck_asp_vendormaterialno();     //檢查是否有品號,若有則檢查多品號設定
                DoCheck_pri_newcostchk();           //檢查材料單是否存在,若不存在則把標記去除

                Mail("庫存銅價自動輸入成功 ");
            }
            catch (Exception ex)
            {
                Mail("庫存銅價自動輸入失敗 " + ex);
            }
        }

        // ===================== 資料庫共用方法 =====================

        //建立 SqlCommand 並帶入參數 (參數用 @p0, @p1 ... 依序對應)
        private static SqlCommand NewCommand(SqlConnection conn, string strSQL, params object[] parameters)
        {
            SqlCommand cmd = new SqlCommand(strSQL, conn);
            cmd.CommandTimeout = 1200;
            for (int i = 0; i < parameters.Length; i++)
            {
                cmd.Parameters.AddWithValue("@p" + i, parameters[i] ?? DBNull.Value);
            }
            return cmd;
        }

        //執行SQL命令
        private static void DoExecuteNonQuery(string strSQL, params object[] parameters)
        {
            using (SqlConnection conn = new SqlConnection(strSQLConnection))
            {
                conn.Open();
                using (SqlCommand cmd = NewCommand(conn, strSQL, parameters))
                {
                    cmd.ExecuteNonQuery();
                }
            }
        }

        //讀取資料,每一筆呼叫一次 onRow
        private static void DoRead(string strSQL, Action<SqlDataReader> onRow, params object[] parameters)
        {
            using (SqlConnection conn = new SqlConnection(strSQLConnection))
            {
                conn.Open();
                using (SqlCommand cmd = NewCommand(conn, strSQL, parameters))
                using (SqlDataReader dr = cmd.ExecuteReader())
                {
                    do
                    {
                        while (dr.Read())
                        {
                            onRow(dr);
                        }
                    } while (dr.NextResult());
                }
            }
        }

        //是否有資料
        private static bool HasRows(string strSQL, params object[] parameters)
        {
            bool found = false;
            DoRead(strSQL, dr => found = true, parameters);
            return found;
        }

        // ===================== 銅價計算 =====================

        private static Double GetCopperPrice()     //取得銅設定價格 = 加權庫存均價 + CN-VN運費
        {
            Double dblSHIP = GetShipping();          //CN-VN運費
            Double dblAvgInv = GetCopperAvgInv();    //加權庫存均價
            return dblAvgInv + dblSHIP;
        }

        private static Double GetShipping()     //取得上個月(昨天所屬月份)的 CN-VN 運費
        {
            Double dblSHIP = 0;
            string strSQL = @"select t2.shipping_RMB as shipping_RMB
                                from (select login_date_from
                                        from copper_price_detail
                                       where login_date_from = @p0
                                       group by login_date_from) t1
                                left join copper_price t2
                                  on t1.login_date_from = t2.login_date";
            string ym = DateTime.Now.AddDays(-1).ToString("yyyy/MM", CultureInfo.InvariantCulture);
            DoRead(strSQL, dr => dblSHIP = Convert.ToDouble(dr["shipping_RMB"]), ym);
            return dblSHIP;
        }

        private static Double GetCopperAvgInv()     //取得庫存加權均價 2024/7 Peggy
        {
            Double dblINVNTD = 0;      //總庫存加權均價
            DoRead(SQL_COPPER_AVG_INV, dr => dblINVNTD += Convert.ToDouble(dr["總庫存加權均價"]));
            return dblINVNTD;
        }

        //MVE + CN 銅庫存加權均價 (內容與原本相同)
        const string SQL_COPPER_AVG_INV = @"DECLARE @vninventory float --MVE銅庫存
	                                        Select @vninventory=SUM(INVMB.MB064)/1000
			                                        From [ERPDB].[TESTMVE1].dbo.INVMB
			                                        Where MB001='A6HA01-8888' 
			                                        Or MB001='H2AA63-0304'

                                            DECLARE @inventory int --CN銅庫存
	                                        Select @inventory=SUM(INVMB.MB064)/1000
					                                        From  [ERPDB].[MSLCN].dbo.INVMB
				                                        Where MB001 like 'A6HA01%'
                                            Select 
                                            ROUND(SUM(IIF(unicop.計算欄=1,unicop.[金額(NTD)],unicop.[採購價(NTD)]*(unicop.[數量(kg)]+unicop.庫存差額)) )
				                                            /SUM(IIF(unicop.計算欄=1,unicop.[數量(kg)],(unicop.[數量(kg)]+unicop.庫存差額))),2) 總庫存加權均價
                                            From 
                                            (
	                                            Select *,
		                                            ROW_NUMBER() Over (Partition By vcopper.計算欄 Order By vcopper.採購日期 DESC) As Sort 
	                                            From
	                                            (
	                                            SELECT
			                                            MVE.TC003 AS 採購日期
			                                            , MVE.TC002 AS 採購單號
			                                            , MVE.TC004 + ' ' + MVEA.MA002 AS 廠商名稱
			                                            , MVED.TD006 AS 規格
			                                            , MVE.TC009 AS 下單方式
			                                            , MVED.TD010 AS ERP採購單價			
			                                            , cum_convert 匯率
                                                        ,CASE WHEN MVED.TD059 = 'T' THEN ROUND((MVED.TD010*cum_convert)/1000,2) ELSE ROUND((MVED.TD010*cum_convert),2) END AS '採購價(NTD)'
                                                        ,CASE WHEN MVED.TD059 = 'T' THEN ROUND(MVED.TD008*1000,0) ELSE ROUND(MVED.TD008,1) END AS '數量(kg)'
			                                            ,ROUND((MVED.TD010 * MVED.TD008) * cum_convert, 2) AS '金額(NTD)'
			                                            ,SUM(MVED.TD008*1000) over(ORDER BY MVE.TC002 DESC) 累加數量
			                                            ,@vninventory 總庫存
			                                            ,@vninventory - SUM(CASE WHEN MVED.TD059 = 'T' THEN MVED.TD008 * 1000 ELSE MVED.TD008 END ) OVER ( ORDER BY MVE.TC002 DESC ROWS BETWEEN UNBOUNDED PRECEDING AND CURRENT ROW ) AS 庫存差額
			                                            ,IIF( @vninventory - SUM(CASE WHEN MVED.TD059 = 'T' THEN MVED.TD008 * 1000 ELSE MVED.TD008 END ) OVER ( ORDER BY MVE.TC002 DESC ROWS BETWEEN UNBOUNDED PRECEDING AND CURRENT ROW ) > 0, '1','0') AS 計算欄
	                                            FROM [ERPDB].[TESTMVE1].dbo.PURTC MVE
		                                            INNER JOIN [ERPDB].[TESTMVE1].dbo.PURTD MVED     ON MVE.TC001 = MVED.TD001 AND MVE.TC002 = MVED.TD002
		                                            INNER JOIN [ERPDB].[TESTMVE1].dbo.PURMA MVEA	 ON MVEA.MA001 = MVE.TC004
		                                            ,CUM--連結PRICE匯率資料

	                                            WHERE (MVE.TC001 = N'M330')--單別
		                                            AND (MVED.TD004 = N'A6HA01-8888')
		                                            AND (MVE.TC003 >=  DATEADD(MONTH,-7,Getdate()) )--採購日期(取前半年)
		                                            AND (MVE.TC003 <= EOMONTH(GETDATE()))--採購日期
		                                            AND (MVE.TC014 = 'Y')
		                                            AND (cum_code = '美金')
                                                    --AND MVED.TD016='Y'--已結案
		                                            AND LEFT(CONVERT(varchar(100), cum_dateok, 112),6)=LEFT(CONVERT(varchar(10), MVE.TC003, 112),6) 
                                                    AND cum_chk='Y'
	                                            ) vcopper

	                                            Union

	                                            Select *,
		                                            ROW_NUMBER() Over (Partition By copper.計算欄 Order By copper.採購日期 DESC) As Sort 
	                                            From
	                                            (
	                                            SELECT 
				                                             CN.TC003 AS 採購日期
				                                            , CN.TC002 AS 採購單號
				                                            , CN.TC004 + ' ' + CNA.MA002 AS 廠商名稱
				                                            , CND.TD006 AS 規格
				                                            , CN.TC009 AS 下單方式
				                                            , CND.TD010 AS 採購單價RMB		
				                                            , cum_convert 匯率
				                                            ,ROUND((CND.TD010*cum_convert)/1.126,2) AS '銅未稅價(NTD)'
				                                            ,CND.TD058 AS 數量
				                                            , ROUND((CND.TD010 * CND.TD058 / 1.126	) * cum_convert, 2) AS '金額(NTD)'
				                                            ,SUM(CND.TD058) over(ORDER BY CN.TC002 DESC,CND.TD003) 累加數量
				                                            ,@inventory 總庫存
				                                            ,(@inventory-SUM(CND.TD058) over(ORDER BY CN.TC002 DESC,CND.TD003)) 庫存差額
				                                            ,IIF((@inventory-SUM(CND.TD058) over(ORDER BY CN.TC002 DESC,CND.TD003) )>0,'1','0') 計算欄
		                                            FROM [ERPDB].[MSLCN].dbo.PURTC CN
			                                            INNER JOIN [ERPDB].[MSLCN].dbo.PURTD CND
				                                            ON CN.TC001 = CND.TD001 AND CN.TC002 = CND.TD002
			                                            INNER JOIN [ERPDB].[MSLCN].dbo.PURMA CNA
				                                            ON CNA.MA001 = CN.TC004
			                                            ,CUM--連結PRICE匯率價史資料

		                                            WHERE (CN.TC001 = N'C330')--單別
			                                            AND (CND.TD004 like N'A6HA01%')--品號	
			                                            AND (CN.TC003 >= DATEADD(MONTH,-7,Getdate()))--採購日期
			                                            AND (CN.TC003 <= EOMONTH(GETDATE()))--採購日期. 當月月底
			                                            AND (CN.TC014 = 'Y')--確認碼
			                                            AND (cum_code = '人民幣')--匯率
                                                        --AND CND.TD016='Y'--已結案
			                                            AND LEFT(CONVERT(varchar(100), cum_dateok, 112),6)=LEFT(CONVERT(varchar(10), CN.TC003, 112),6) 
                                                        AND cum_chk='Y'
	                                            ) copper
                                            ) unicop
                                            Where unicop.計算欄=1
                                            Or (unicop.計算欄=0 And unicop.Sort=1)";

        // ===================== 火車頭 asp 更新 =====================

        private static void GetAsp(string strID)     //取得asp參數
        {
            bool found = false;
            DoRead("select * from asp where asp_id = @p0", dr =>
            {
                found = true;
                asp_id = (string)dr["asp_id"];
                asp_type = (string)dr["asp_type"];
                asp_name = (string)dr["asp_name"];
                asp_um = (string)dr["asp_um"];
                asp_purprice = (Double)dr["asp_purprice"];
                asp_standprice = (Double)dr["asp_standprice"];
                asp_vendorid = (string)dr["asp_vendorid"];
                asp_currency = (string)dr["asp_currency"];
                asp_czf = (string)dr["asp_czf"];
                asp_tjjz = (Double)dr["asp_tjjz"];
                asp_area = (string)dr["asp_area"];
                asp_safeqty = (Double)dr["asp_safeqty"];
                asp_weight = (Double)dr["asp_weight"];
                asp_purleadtime = (Double)dr["asp_purleadtime"];
                asp_makeleadtime = (Double)dr["asp_makeleadtime"];
                asp_location = (string)dr["asp_location"];
                asp_purchprice = (Double)dr["asp_purchprice"];
                asp_purcurrency = (string)dr["asp_purcurrency"];
                asp_dummyflag = (int)dr["asp_dummyflag"];
                asp_pricecal = (string)dr["asp_pricecal"];
                asp_vendormaterialno = (string)dr["asp_vendormaterialno"];
                asp_spec = (string)dr["asp_spec"];
                asp_line = (string)dr["asp_line"];
                asp_od = (string)dr["asp_od"];
                asp_multinum = (string)dr["asp_multinum"];
                asp_vnweight = (Double)dr["asp_vnweight"];
                asp_vnpcs = (Double)dr["asp_vnpcs"];
                asp_lengum = (string)dr["asp_lengum"];
                asp_oddate = ((DateTime)dr["asp_oddate"]).ToString("yyyy/MM/dd");
                asp_oduser = (string)dr["asp_oduser"];
            }, strID);
            if (!found)
            {
                throw new Exception("火車頭 asp 找不到材料: " + strID);
            }
        }

        private static void DoUpdate_asp()     //更新asp資料
        {
            DoExecuteNonQuery(@"exec asp_save1 @p0, @p1, @p2, @p3, @p4, @p5, @p6, @p7, @p8, @p9,
                                               @p10, @p11, @p12, @p13, @p14, '', @p15, @p16, @p17, @p18,
                                               @p19, @p20",
                asp_id, asp_type, asp_name, asp_um, asp_purprice, asp_standprice, asp_vendorid, asp_currency, asp_czf, asp_tjjz.ToString(),
                asp_area, asp_safeqty, asp_weight, asp_purleadtime, asp_makeleadtime, asp_purchprice, asp_purcurrency, asp_dummyflag, asp_pricecal,
                asp_vendormaterialno, asp_spec);
        }

        private static void DoUpdate_asp_od()     //更新審核+越南材料check
        {
            string odtmp = (asp_od.Length > 0 && asp_od[0] == 'Y' ? "Y" : " ")
                         + (asp_od.Length > 1 && asp_od[1] == 'Y' ? "Y" : " ");
            DoExecuteNonQuery(@"update asp
                                   set asp_od = @p0,
                                       asp_oddate = @p1,
                                       asp_oduser = @p2,
                                       asp_multinum = @p3
                                 where asp_id = @p4",
                odtmp, oddate, oduser, asp_multinum, asp_id);
        }

        private static void DoUpdate_asp_line()     //更新越南運費計重
        {
            //使用asp_line欄位來記錄越南運費計重,asp_vnweight記錄重量,asp_vnpcs記錄數量
            if (asp_line == "Y")
            {
                DoExecuteNonQuery("update asp set asp_line='Y', asp_vnweight=@p0, asp_vnpcs=@p1 where asp_id=@p2",
                    asp_vnweight, asp_vnpcs, asp_id);
            }
            else
            {
                DoExecuteNonQuery("update asp set asp_line='', asp_vnweight=0, asp_vnpcs=0 where asp_id=@p0 and asp_line='Y'",
                    asp_id);
            }
            DoUpdateWeight();   //更新計重重量
        }

        private static void DoUpdateWeight()     //更新計重重量
        {
            //先把客戶清單讀出來,再逐一更新 (避免讀取中又開新連線)
            List<string> customerIds = new List<string>();
            DoRead(@"SELECT distinct pri_customerid from pri with (nolock)
                      where pri_part in (select pub_vnfreight from pub)
                        and pri_customerid in (select pri_customerid from pri where pri_part = @p0)",
                dr => customerIds.Add((string)dr["pri_customerid"]), asp_id);

            foreach (string vid in customerIds)
            {
                Values V = GetValues(vid);       //取得vqtycal;vqtysum;
                DoExecuteNonQuery(@"update pri
                                       set pri_perqty = round(@p0, 6),
                                           pri_perqtycal = @p1,
                                           pri_cost = round(pri_tbprice * round(@p0, 6), 6),
                                           pri_costflag = 'Y'
                                     where pri_customerid = @p2
                                       and pri_part in (select pub_vnfreight from pub)",
                    V.vqtysum, V.vqtycal, vid);
            }
        }

        private static string Fmt(double d)      //數字轉字串(不用科學記號)
        {
            return d.ToString("0." + new string('#', 339));
        }

        private static Values GetValues(string vid)      //取得vqtycal;vqtysum;
        {
            Values V = new Values();
            V.vqtycal = "";
            V.vqtysum = 0;
            DoRead(@"SELECT pri_perqty, isnull(asp_vnweight,0) 'asp_vnweight', isnull(asp_vnpcs,0) 'asp_vnpcs'
                       from pri with (nolock) left join asp on asp_id = pri_part
                      where pri_customerid = @p0 and asp_line = 'Y'", dr =>
            {
                double perqty = (double)dr["pri_perqty"];
                string cal;
                double sum;
                if (dr["asp_vnweight"].ToString() == "0")
                {
                    cal = Fmt(perqty);
                    sum = perqty;
                }
                else
                {
                    double vnweight = (double)dr["asp_vnweight"];
                    double vnpcs = (double)dr["asp_vnpcs"];
                    cal = Fmt(vnweight) + "/" + Fmt(vnpcs) + "*" + Fmt(perqty);
                    sum = vnweight / vnpcs * perqty;
                }
                V.vqtycal = V.vqtycal == "" ? cal : V.vqtycal + "+" + cal;
                V.vqtysum = V.vqtysum + sum;
            }, vid);
            return V;
        }

        private static void DoUpdate_asp_lengum()     //線材材料UL標記
        {
            asp_lengum = asp_lengum == "Y" ? "Y" : "";
            DoExecuteNonQuery("update asp set asp_lengum=@p0 where asp_id=@p1", asp_lengum, asp_id);
        }

        private static void DoCheck_asp_vendormaterialno()     //檢查是否有品號,若有則檢查多品號設定
        {
            if (asp_vendormaterialno != "")
            {
                bool chknum = HasRows("SELECT 1 From aspnum where aspnum_id = @p0 and aspnum_num = @p1",
                    asp_id, asp_vendormaterialno);
                if (!chknum)    //檢查多品號中是否已有資料,若有才處理,若沒有則要先建立好品號資料才能儲存
                {
                    DoExecuteNonQuery(@"INSERT INTO [dbo].[aspnum]
                                        ([aspnum_id],[aspnum_num],[aspnum_modifydate],[aspnum_price],[aspnum_currency],[aspnum_memo],[aspnum_pricecal],[aspnum_vendorid],[aspnum_spec],[aspnum_um])
                                        VALUES (@p0, @p1, @p2, @p3, @p4, @p5, @p6, @p7, @p8, @p9)",
                        asp_id, asp_vendormaterialno, DateTime.Now.ToString("yyyy/MM/dd"), asp_purprice, asp_currency,
                        asp_czf, asp_pricecal, asp_vendorid, asp_spec, asp_um);
                }
            }
            else
            {
                DoExecuteNonQuery("delete from aspnum where aspnum_id = @p0", asp_id);
            }
        }

        private static void DoCheck_pri_newcostchk()     //檢查材料單是否存在,若不存在則把標記去除
        {
            if (!HasRows("select 1 from pri where pri_customerid = @p0 and pri_newcostchk like 'Y%'", asp_id))
            {
                DoExecuteNonQuery("update asp set asp_name='' where asp_id=@p0", asp_id);
            }
        }

        // ===================== 通知 =====================

        private static void Mail(string strResult)   //發送MAIL
        {
            string from = ConfigurationManager.AppSettings["MailFrom"];
            using (MailMessage MyMail = new MailMessage())
            using (SmtpClient MySMTP = new SmtpClient(ConfigurationManager.AppSettings["SmtpHost"],
                                                      int.Parse(ConfigurationManager.AppSettings["SmtpPort"] ?? "25")))
            {
                MyMail.From = new MailAddress(from);
                foreach (string to in (ConfigurationManager.AppSettings["MailTo"] ?? "").Split(new[] { ';', ',' }, StringSplitOptions.RemoveEmptyEntries))
                {
                    MyMail.To.Add(to.Trim());
                }
                MyMail.Subject = "庫存銅價設定資訊";
                MyMail.Body = strResult + "\r\n" + DateTime.Now.AddMonths(-1).ToString("yyyy/MM") + "銅價為:" + asp_purprice + "\r\n" + "結束時間:" + DateTime.Now.ToString();
                MyMail.IsBodyHtml = false;
                MySMTP.Credentials = new System.Net.NetworkCredential(from, ConfigurationManager.AppSettings["MailPassword"]);
                MySMTP.Send(MyMail);
            }
        }
    }
}
