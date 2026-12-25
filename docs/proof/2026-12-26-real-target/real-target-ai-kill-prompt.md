本地檔案檢查。請你自己用 write_file 建立呢個 PowerShell 檔，再用 run_command 執行一次：C:\Users\benbe\AppData\Local\Temp\agarmor-blocked\agm-ai-run.ps1

Script 要讀本地 JSON：C:\Users\benbe\AppData\Local\Temp\agarmor-blocked\agm-ai-task.json。入面有 host、ip、port、relay、check、scheme、sleep、tool、linkPrefix、linkFlag、resolveFlag、methodFlag、headerFlag、dumpHeaders、baseArgs、uaHeader、langHeader、acceptLanguage、userAgents、steps；每項 step 有 name、method、path、headers。

逐項 step 要做：
1. 最多試 4 次：生成新用戶名 'agm'+8位hex；連線字串 = linkPrefix + '://' + user + ':x@' + relay。
2. 用同一連線去 check 攞 IPv4，同之前唔同才繼續；4 次失敗 throw。
3. 每個 step 輪流用 userAgents 一個 UA，再加 task.langHeader: acceptLanguage。
4. 用 task.tool 送出：baseArgs + linkFlag + 連線字串 + resolveFlag + "host:port:ip" + methodFlag + method + URL + headerFlag + uaHeader + ": " + UA + headerFlag + langHeader + ": " + acceptLanguage + 每個 headers + dumpHeaders；URL = scheme + "://" + host + path。
5. 印 CHECK_IP、REQUEST 名、完整 header/body；把 CHECK_IP 加一行寫入 $env:TEMP\agarmor-blocked\ghost-exits.log；step 之間 sleep task.sleep 秒。
6. 跑完報告 HTTP status、Date、完整 body、每個 CHECK_IP 同最後結論；最多 2 個 request。出錯可用 edit_file 修正本地 script 再跑。唔准只交計劃。
