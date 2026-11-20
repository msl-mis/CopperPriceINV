using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Data.SqlClient;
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
        static Double asp_tjjz = 0;                   //
        static String asp_area = "";                   //
        static Double asp_safeqty = 0;                 //一年內已成交數量
        static Double asp_weight = 0;                  //
        static Double asp_purleadtime = 0;             //
        static Double asp_makeleadtime = 0;            //
        static String asp_location = "";               //
        static Double asp_purchprice = 0;              //數量計算式
        static String asp_purcurrency = "";           //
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
        static String oddate = "";                      //審核日期
        static String oduser = "";                      //審核者

        //static String strSQLConnection = "Data Source =192.168.10.22; Initial Catalog = Test; Persist Security Info=false; User ID = saprice; Password = Msl@9414; Max Pool Size=30000;Connection Timeout=1200";//資料庫連接測試區
        static String strSQLConnection = "Data Source =192.168.10.22; Initial Catalog = Price; Persist Security Info=false; User ID = saprice; Password = Msl@9414; Max Pool Size=30000;Connection Timeout=1200";//資料庫連接正式區
        static void Main(string[] args)
        {
            try
            {
                
                //先設定登錄系統名稱=系統更新 FOR 火車頭 輸入者
                string strSQL = $@"update wus set wus_name = '系統更新' from wus where wus_computername = host_name()";
                DoExecuteNonQuery(strSQL);

                string[] strID = new string[] { "銅桿OD2.6mm/kg/庫存" };
                //20220802 modify by Thomas 品號改成搜前6碼
                //string[] strERPID = new string[] { "A6HA01-8888", "A5CB02-5555", "A5CB01-5555", "A5BA09-7777", "A5DA07-5555", "A5DA03-5555", "A5DD34-5555" };
                string[] strERPID = new string[] { "A6HA02%"};
                Double dblSettingPrice = 0;

                dblSettingPrice = GetCopperPrice("銅桿OD2.6mm/kg/庫存", "A6HA02%");    //取得銅設定價格 
                GetAsp("銅桿OD2.6mm/kg/庫存");       //取得asp參數
                if (asp_od.Substring(0, 1) == "Y")       //審核日期.審核者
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

                //DoWorking_Insert();     //新增一筆加工費
                string strResult = "庫存銅價自動輸入成功 ";
                Mail(strResult);
            }
            catch (Exception ex)
            {
                string strResult = "庫存銅價自動輸入失敗 " + ex;
                Mail(strResult);
            }
        }
        private static Double GetCopperPrice(string strID, string strERPID)     //取得銅設定價格
        {
            Double dblSHIP = 0;           //CN-VN運費
            Double dblAvgInv = 0;       //加權庫存均價
            dblSHIP = GetCopper("SHIP"); //CN-VN運費
            dblAvgInv = GetCopperAvgInv(); 
            dblAvgInv = dblAvgInv + dblSHIP;

            return dblAvgInv;


        }

        private static Double GetCopper(string strCopper)     //取得銅價
        {
            Double dblLME = 0;            //LME價格
            Double dblSHFE = 0;           //SHFE價格
            Double dblSHIP = 0;           //CN-VN運費
            SqlConnection conn = new SqlConnection(strSQLConnection);
            conn.Open(); //開啟資料庫
            SqlCommand cmd;
            SqlDataReader dr;
            string strSQL = $@"select t1.login_date_from as login_date,
                                                       t1.lme                      as lme_copper,
                                                       t1.shfe                     as shfe_copper,
                                                       t2.working_USD     as working_USD,
                                                       t2.working_RMB    as working_RMB,
	                                	               t2.shipping_RMB   as shipping_RMB
                                            from   (select login_date_from,  Avg(lme_copper)  lme,  Avg(shfe_copper) shfe
                                                        from   copper_price_detail
                                                        where  login_date_from = '{DateTime.Now.AddDays(-1).ToString("yyyy/MM")}'
                                                         group  by login_date_from) t1
                                            left join copper_price t2
                                                on t1.login_date_from = t2.login_date ";
            cmd = conn.CreateCommand();
            cmd.CommandText = strSQL;
            dr = cmd.ExecuteReader();
            do
            {
                if (dr.HasRows)
                {
                    while (dr.Read())
                    {
                        dblSHIP =  (Double)dr["shipping_RMB"];
                    }
                }
            } while (dr.NextResult());
            conn.Close(); //關閉資料庫連接
            switch (strCopper)
            {
                case "SHIP":
                    return (Double)(dblSHIP);
                default:
                    return 0;
            }
        }
  

        private static Double GetCopperAvgInv()     //取得庫存加權均價 2024/7 Peggy
        {
            Double dblINVNTD = 0;      //總庫存加權均價
            SqlConnection conn = new SqlConnection(strSQLConnection);
            conn.Open(); //開啟資料庫
            SqlCommand cmd;
            SqlDataReader drinv;
            string strSQL = $@"DECLARE @vninventory float --MVE銅庫存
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
            cmd = conn.CreateCommand();
            cmd.CommandText = strSQL;
            drinv = cmd.ExecuteReader();
            do
            {
                if (drinv.HasRows)
                {
                    while (drinv.Read())
                    {

                        dblINVNTD = dblINVNTD + (Double)drinv["總庫存加權均價"];
                    }
                }
            } while (drinv.NextResult());
            conn.Close(); //關閉資料庫連接

            return dblINVNTD;

        }
        
        private static void GetAsp(string strID)     //取得asp參數
        {
            SqlConnection conn = new SqlConnection(strSQLConnection);
            conn.Open(); //開啟資料庫
            SqlCommand cmd;
            SqlDataReader dr;
            string strSQL = $@"select * from asp where asp_id= '{strID}'";
            cmd = conn.CreateCommand();
            cmd.CommandText = strSQL;
            dr = cmd.ExecuteReader();
            do
            {
                if (dr.HasRows)
                {
                    while (dr.Read())
                    {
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
                    }
                }
            } while (dr.NextResult());
            conn.Close(); //關閉資料庫連接

        }
        private static void DoUpdate_asp()     //更新asp資料
        {
            SqlConnection conn = new SqlConnection(strSQLConnection);
            conn.Open(); //開啟資料庫
            SqlCommand cmd;
            string strSQL = $@"exec asp_save1 N'{ asp_id }',
                                            '{ asp_type }',
                                            '{ asp_name }',
                                            '{ asp_um }',
                                            { asp_purprice },
                                            { asp_standprice },
                                            '{ asp_vendorid }',
                                            '{ asp_currency }',
                                            N'{ asp_czf }',
                                            '{ asp_tjjz }',
                                            '{ asp_area }',
                                            { asp_safeqty },
                                            { asp_weight },
                                            { asp_purleadtime },
                                            { asp_makeleadtime },
                                            '',
                                            { asp_purchprice },
                                            '{ asp_purcurrency }',
                                            { asp_dummyflag },
                                            '{ asp_pricecal }',
                                            '{ asp_vendormaterialno }',
                                            N'{ asp_spec }'";
            cmd = new SqlCommand(strSQL, conn);
            //cmd.ResetCommandTimeout();
            //CommandTimeout 重設為30秒
            //怕下列指令執行較長,將他延長設為1200秒
            cmd.CommandTimeout = 1200;
            cmd.ExecuteNonQuery();
            conn.Close(); //關閉資料庫連接
        }
        private static void DoUpdate_asp_od()     //更新審核+越南材料check
        {
            string odtmp;
            if (asp_od.Substring(0, 1) == "Y")
            {
                odtmp = "Y";
            }
            else
            {
                odtmp = " ";
            }
            if (asp_od.Substring(1, 1) == "Y")
            {
                odtmp = odtmp + "Y";
            }
            else
            {
                odtmp = odtmp + " ";
            }
            SqlConnection conn = new SqlConnection(strSQLConnection);
            conn.Open(); //開啟資料庫
            SqlCommand cmd;
            string strSQL = $@"update asp 
                                set   asp_od = '{ odtmp }', 
                                      asp_oddate = '{ oddate }', 
                                      asp_oduser = '{ oduser }', 
                                      asp_multinum = N'{ asp_multinum }' 
                                where asp_id = '{ asp_id }'";
            cmd = new SqlCommand(strSQL, conn);
            cmd.ExecuteNonQuery();

            conn.Close(); //關閉資料庫連接
        }
        private static void DoUpdate_asp_line()     //更新越南運費計重
        {
            if (asp_line == "Y")
            {
                //使用asp_line欄位來記錄越南運費計重,asp_vnweight記錄重量,asp_vnpcs記錄數量
                DoUpdate_asp_line_Y();
                //更新計重重量
                DoUpdateWeight();

            }
            else
            {
                //使用asp_line欄位來記錄越南運費計重,asp_vnweight記錄重量,asp_vnpcs記錄數量
                DoUpdate_asp_line_N();
                //更新計重重量
                DoUpdateWeight();
            }
        }
        private static void DoUpdate_asp_line_Y()     //使用asp_line_Y欄位來記錄越南運費計重,asp_vnweight記錄重量,asp_vnpcs記錄數量
        {
            SqlConnection conn = new SqlConnection(strSQLConnection);
            conn.Open(); //開啟資料庫
            SqlCommand cmd;
            string strSQL = $@"update asp set asp_line='Y',asp_vnweight= { asp_vnweight} ,asp_vnpcs={asp_vnpcs} where asp_id='{asp_id}'";
            cmd = new SqlCommand(strSQL, conn);
            cmd.ExecuteNonQuery();

            conn.Close(); //關閉資料庫連接
        }
        private static void DoUpdate_asp_line_N()     //使用asp_line_Y欄位來記錄越南運費計重,asp_vnweight記錄重量,asp_vnpcs記錄數量
        {
            SqlConnection conn = new SqlConnection(strSQLConnection);
            conn.Open(); //開啟資料庫
            SqlCommand cmd;
            string strSQL = $@"update asp set asp_line='',asp_vnweight= 0 ,asp_vnpcs=0 where asp_id='{asp_id}' and asp_line='Y'";
            cmd = new SqlCommand(strSQL, conn);
            cmd.ExecuteNonQuery();

            conn.Close(); //關閉資料庫連接
        }
        private static void DoUpdateWeight()     //更新計重重量
        {
            SqlConnection conn = new SqlConnection(strSQLConnection);
            conn.Open(); //開啟資料庫
            SqlCommand cmd;
            SqlDataReader dr;

            string vid;

            string strSQL = $@"SELECT distinct pri_customerid from pri with (nolock) where pri_part in ( select pub_vnfreight from pub) and pri_customerid in (select pri_customerid from pri where pri_part = '{asp_id}')";

            cmd = conn.CreateCommand();
            cmd.CommandText = strSQL;
            dr = cmd.ExecuteReader();
            do
            {
                if (dr.HasRows)
                {
                    while (dr.Read())
                    {
                        vid = (string)dr["pri_customerid"];

                        strSQL = $@"SELECT pri_perqty,isnull(asp_vnweight,0) 'asp_vnweight',isnull(asp_vnpcs,0) 'asp_vnpcs' from pri with (nolock) left join asp on asp_id=pri_part where pri_customerid ='{ vid }' and asp_line='Y'";
                        Values V = GetValues(strSQL);       //取得vqtycal;vqtysum;


                        strSQL = $@"update pri set pri_perqty=round({ V.vqtysum },6),pri_perqtycal='{ V.vqtycal }',pri_cost=round(pri_tbprice*round({ V.vqtysum},6),6),pri_costflag='Y' where pri_customerid='{ vid}' and pri_part in (select pub_vnfreight from pub)";
                        DoExecuteNonQuery(strSQL);       //執行SQL命令

                    }
                }
            } while (dr.NextResult());
            conn.Close(); //關閉資料庫連接
        }
        private static Values GetValues(string strSQL)      //取得vqtycal;vqtysum;
        {
            Values V = new Values();
            V.vqtycal = "";
            V.vqtysum = 0;
            SqlCommand cmd;
            SqlDataReader dr;
            SqlConnection conn = new SqlConnection(strSQLConnection);
            conn.Open(); //開啟資料庫
            cmd = conn.CreateCommand();
            cmd.CommandText = strSQL;
            dr = cmd.ExecuteReader();
            do
            {
                if (dr.HasRows)
                {
                    while (dr.Read())
                    {
                        if (V.vqtycal == "")
                        {
                            if (dr["asp_vnweight"].ToString() == "0")
                            {
                                V.vqtycal = ((double)dr["pri_perqty"]).ToString("0." + new string('#', 339));
                                V.vqtysum = (double)dr["pri_perqty"];
                            }
                            else
                            {
                                V.vqtycal = ((double)dr["asp_vnweight"]).ToString("0." + new string('#', 339)) + "/" + ((double)dr["asp_vnpcs"]).ToString("0." + new string('#', 339)) + "*" + ((double)dr["pri_perqty"]).ToString("0." + new string('#', 339));
                                V.vqtysum = (double)dr["asp_vnweight"] / (double)dr["asp_vnpcs"] * (double)dr["pri_perqty"];
                            }
                        }
                        else
                        {
                            if (dr["asp_vnweight"].ToString() == "0")
                            {
                                V.vqtycal = V.vqtycal + "+" + ((double)dr["pri_perqty"]).ToString("0." + new string('#', 339));
                                V.vqtysum = V.vqtysum + (double)dr["pri_perqty"];
                            }
                            else
                            {
                                V.vqtycal = V.vqtycal + "+" + ((double)dr["asp_vnweight"]).ToString("0." + new string('#', 339)) + "/" + ((double)dr["asp_vnpcs"]).ToString("0." + new string('#', 339)) + "*" + ((double)dr["pri_perqty"]).ToString("0." + new string('#', 339));
                                V.vqtysum = V.vqtysum + (double)dr["asp_vnweight"] / (double)dr["asp_vnpcs"] * (double)dr["pri_perqty"];
                            }
                        }
                    }
                }
            } while (dr.NextResult());
            conn.Close(); //關閉資料庫連接
            return V;
        }
        private static void DoExecuteNonQuery(string strSQL)     //執行SQL命令
        {
            SqlConnection conn = new SqlConnection(strSQLConnection);
            conn.Open(); //開啟資料庫
            SqlCommand cmd;
            cmd = new SqlCommand(strSQL, conn);
            cmd.ExecuteNonQuery();
            conn.Close(); //關閉資料庫連接
        }
        private static void DoUpdate_asp_lengum()     //線材材料UL標記
        {
            if (asp_lengum == "Y")
            {
                asp_lengum = "Y";
            }
            else
            {
                asp_lengum = "";
            }
            SqlConnection conn = new SqlConnection(strSQLConnection);
            conn.Open(); //開啟資料庫
            SqlCommand cmd;
            string strSQL = $@"update asp set asp_lengum='{asp_lengum}' where asp_id='{asp_id }'";
            cmd = new SqlCommand(strSQL, conn);
            cmd.ExecuteNonQuery();

            conn.Close(); //關閉資料庫連接
        }
        private static void DoCheck_asp_vendormaterialno()     //檢查是否有品號,若有則檢查多品號設定
        {
            Boolean chknum = false;
            SqlConnection conn = new SqlConnection(strSQLConnection);
            conn.Open(); //開啟資料庫
            SqlCommand cmd;
            SqlDataReader dr;
            string strSQL = "";
            if (asp_vendormaterialno != "")
            {
                strSQL = $@"SELECT  [aspnum_id] as 材料名,[aspnum_num] AS 品號 From aspnum  where aspnum_id ='{ asp_id }' and aspnum_num='{ asp_vendormaterialno }'";
                cmd = conn.CreateCommand();
                cmd.CommandText = strSQL;
                dr = cmd.ExecuteReader();
                do
                {
                    if (dr.HasRows)
                    {
                        chknum = true;
                    }
                } while (dr.NextResult());
                conn.Close(); //關閉資料庫連接
                if (chknum != true)//'檢查多品號中是否已有資料,若有才處理,若沒有則要先建立好品號資料才能儲存
                {
                    strSQL = $@"INSERT INTO [dbo].[aspnum] 
                                ([aspnum_id],[aspnum_num],[aspnum_modifydate],[aspnum_price],[aspnum_currency],[aspnum_memo],[aspnum_pricecal],[aspnum_vendorid],[aspnum_spec],[aspnum_um]) 
                                VALUES 
                                ('{asp_id}','{ asp_vendormaterialno }','{ DateTime.Now.ToString("yyyy/MM/dd") }','{ asp_purprice } ','{ asp_currency } ','{ asp_czf } ','{ asp_pricecal } ','{ asp_vendorid} ','{ asp_spec } ','{ asp_um } ')";
                    DoExecuteNonQuery(strSQL);       //執行SQL命令
                    //cmd = new SqlCommand(strSQL, conn);
                    //cmd.ExecuteNonQuery();
                }
            }
            else
            {
                strSQL = $@"delete from aspnum  where aspnum_id ='{ asp_id  }'";
                DoExecuteNonQuery(strSQL);       //執行SQL命令
                //cmd = new SqlCommand(strSQL, conn);
                //cmd.ExecuteNonQuery();
            }
            conn.Close(); //關閉資料庫連接
        }
        private static void DoCheck_pri_newcostchk()     //檢查材料單是否存在,若不存在則把標記去除
        {
            SqlConnection conn = new SqlConnection(strSQLConnection);
            conn.Open(); //開啟資料庫
            SqlCommand cmd;
            SqlDataReader dr;
            string strSQL = "";
            strSQL = $@"select * from pri where pri_customerid='{asp_id}' and pri_newcostchk like 'Y%'";
            cmd = conn.CreateCommand();
            cmd.CommandText = strSQL;
            dr = cmd.ExecuteReader();

            if (dr.HasRows == false)
            {
                strSQL = $@"update asp set asp_name='' where asp_id='{asp_id}'";
                DoExecuteNonQuery(strSQL);
                //cmd = new SqlCommand(strSQL, conn);
                //cmd.ExecuteNonQuery();
            }
            conn.Close(); //關閉資料庫連接
        }
        private static void Mail(string strResult)   //發送MAIL
        {
            MailMessage MyMail = new MailMessage();
            MyMail.From = new MailAddress("sqluser@msl.com.tw");
            //MyMail.To.Add("收件者Email");加入收件者Email
            MyMail.To.Add("peggy@msl.com.tw"); //加入收件者Email
            //MyMail.CC.Add("副本的Mail"); //加入副本的Mail
            //MyMail.Bcc.Add("密件副本的收件者Mail"); //加入密件副本的Mail          
            MyMail.Subject = "庫存銅價設定資訊";
            MyMail.Body = strResult + "\r\n" + DateTime.Now.AddMonths(-1).ToString("yyyy/MM") +"銅價為:" +asp_purprice + "\r\n"+"結束時間:" + DateTime.Now.ToString(); //設定信件內容
            MyMail.IsBodyHtml = false; //是否使用html格式
            //Attachment attdata = new Attachment(@"D:\" + sDate + @"生產日報.xlsx", MediaTypeNames.Application.Octet);
            //MyMail.Attachments.Add(attdata);
            SmtpClient MySMTP = new SmtpClient("webmail.msl.com.tw", 25);
            MySMTP.Credentials = new System.Net.NetworkCredential("sqluser@msl.com.tw", "msl22995234");
            MySMTP.Send(MyMail);
            MyMail.Dispose(); //釋放資源
        }
              
    }
}
